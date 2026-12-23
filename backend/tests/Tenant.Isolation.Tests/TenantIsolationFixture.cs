using System.Data.Common;
using System.Net.Http.Headers;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Core.Infrastructure.Persistence;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Docs.Infrastructure.Persistence;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Closeout.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence.Interceptors;
using Construction.Persistence.Tenancy;
using Construction.Planning.Infrastructure.Persistence;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Core.Application.Entitlements;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Identity;
using PlatformTenant = Construction.Platform.Core.Domain.Tenancy.Tenant;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.Persistence;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Tenant.Isolation.Tests;

/// <summary>
/// Shared PostgreSQL + WebApplicationFactory fixture for PLT-113 tenant isolation tests.
/// Supports two explicit opt-in modes:
/// 1) Testcontainers mode (INTEGRATION_TESTS_ENABLED=true): isolated postgres:17-alpine container.
/// 2) Live PostgreSQL mode (LIVE_PG_ENABLED=true): creates a uniquely named temporary database
///    ("construction_ti_&lt;guid&gt;") on the configured PostgreSQL server without touching the
///    existing "construction" database, and drops ONLY the database created by this fixture run.
/// </summary>
public sealed class TenantIsolationFixture : IAsyncLifetime
{
    private const string TempDatabasePrefix = "construction_ti_";
    private const string DefaultLiveMaintenanceConnectionString =
        "Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres_dev";
    private const string DefaultAppPassword = "app_dev_pw";
    private const string DefaultDispatcherPassword = "dispatcher_dev_pw";

    private static readonly HashSet<string> ProtectedDatabaseNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "construction",
        "postgres",
        "template0",
        "template1"
    };

    // Foundation modules ("platform", "core", "reporting_basic") are implicitly always active per
    // Release1ModuleCatalog.Modules / TenantModuleEntitlement.EvaluateEffectiveStatus and do not
    // require explicit entitlement grants. Non-foundation modules are ordered to satisfy DependsOn ("cost" before "cash").
    private static readonly string[] NonFoundationModuleCodes =
    [
        "planning",
        "docs",
        "procurement",
        "cost",
        "cash",
        "contracts",
        "closeout"
    ];

    private PostgreSqlContainer? _container;
    private WebApplicationFactory<Program>? _factory;
    private string? _liveMaintenanceConnectionString;
    private string? _createdDatabaseName;
    private bool _createdByThisFixture;

    private static bool IsEnvTrue(string variableName) => string.Equals(
        Environment.GetEnvironmentVariable(variableName),
        "true",
        StringComparison.OrdinalIgnoreCase);

    public static bool HasConflictingModes =>
        IsEnvTrue("INTEGRATION_TESTS_ENABLED") && IsEnvTrue("LIVE_PG_ENABLED");

    public static bool UseTestcontainers =>
        IsEnvTrue("INTEGRATION_TESTS_ENABLED") && !IsEnvTrue("LIVE_PG_ENABLED");

    public static bool UseLivePostgreSql =>
        IsEnvTrue("LIVE_PG_ENABLED") && !IsEnvTrue("INTEGRATION_TESTS_ENABLED");

    public static bool Enabled =>
        IsEnvTrue("INTEGRATION_TESTS_ENABLED") || IsEnvTrue("LIVE_PG_ENABLED");

    public string AdminConnectionString { get; private set; } = string.Empty;

    public string AppConnectionString { get; private set; } = string.Empty;

    public string DispatcherConnectionString { get; private set; } = string.Empty;

    public string? CreatedLiveDatabaseName => _createdByThisFixture ? _createdDatabaseName : null;

    public WebApplicationFactory<Program> Factory =>
        _factory ?? throw new InvalidOperationException("TenantIsolationFixture has not been initialized.");

    public async Task InitializeAsync()
    {
        if (!Enabled)
        {
            return;
        }

        if (HasConflictingModes)
        {
            throw new InvalidOperationException(
                "Conflicting tenant isolation test modes: both INTEGRATION_TESTS_ENABLED=true and LIVE_PG_ENABLED=true are set. Enable only one mode.");
        }

        try
        {
            if (UseTestcontainers)
            {
                await InitializeTestcontainerAsync();
            }
            else if (UseLivePostgreSql)
            {
                await InitializeLivePostgreSqlAsync();
            }

            EnsureSafeMigrationTarget(AdminConnectionString, UseLivePostgreSql);
            await MigrateAllModulesAsync();

            // Extensions were created after initial connections loaded type metadata.
            NpgsqlConnection.ClearAllPools();

            _factory = CreateHostFactory();
        }
        catch (Exception initEx)
        {
            try
            {
                await DisposeAsync();
            }
            catch (Exception cleanupEx)
            {
                throw new AggregateException(
                    "TenantIsolationFixture initialization failed and cleanup also threw an exception.",
                    initEx,
                    cleanupEx);
            }

            throw;
        }
    }

    public async Task DisposeAsync()
    {
        var exceptions = new List<Exception>();

        var factory = _factory;
        _factory = null;
        if (factory is not null)
        {
            try
            {
                await factory.DisposeAsync();
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        }

        NpgsqlConnection.ClearAllPools();

        var container = _container;
        _container = null;
        if (container is not null)
        {
            try
            {
                await container.DisposeAsync();
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        }

        if (_createdByThisFixture
            && !string.IsNullOrWhiteSpace(_createdDatabaseName)
            && !string.IsNullOrWhiteSpace(_liveMaintenanceConnectionString))
        {
            var dbToDrop = _createdDatabaseName;
            var maintenanceConn = _liveMaintenanceConnectionString;
            _createdByThisFixture = false;
            _createdDatabaseName = null;

            try
            {
                await DropCreatedLiveDatabaseAsync(maintenanceConn, dbToDrop);
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        }

        AdminConnectionString = string.Empty;
        AppConnectionString = string.Empty;
        DispatcherConnectionString = string.Empty;

        if (exceptions.Count == 1)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exceptions[0]).Throw();
        }
        else if (exceptions.Count > 1)
        {
            throw new AggregateException("One or more errors occurred while disposing TenantIsolationFixture.", exceptions);
        }
    }

    /// <summary>
    /// Opens a non-pooled raw NpgsqlConnection as the restricted <c>app</c> role (subject to RLS).
    /// Disabling pooling ensures no session-level <c>app.tenant_id</c> can leak across assertions.
    /// </summary>
    public async Task<NpgsqlConnection> OpenAppConnectionAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(AppConnectionString))
        {
            throw new InvalidOperationException("TenantIsolationFixture has not been initialized.");
        }

        var csb = new NpgsqlConnectionStringBuilder(AppConnectionString) { Pooling = false };
        var conn = new NpgsqlConnection(csb.ConnectionString);
        await conn.OpenAsync(ct);
        return conn;
    }

    /// <summary>Opens a raw NpgsqlConnection as the admin/migrator role (for seeding and verification only).</summary>
    public async Task<NpgsqlConnection> OpenAdminConnectionAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(AdminConnectionString))
        {
            throw new InvalidOperationException("TenantIsolationFixture has not been initialized.");
        }

        var conn = new NpgsqlConnection(AdminConnectionString);
        await conn.OpenAsync(ct);
        return conn;
    }

    /// <summary>
    /// Provisions an active tenant with system roles, requested users, and active entitlements for all 8 modules.
    /// Mirrors <c>GoldenTenantSeeder.ProvisionTenantAsync</c>.
    /// </summary>
    public async Task<(Guid TenantId, Dictionary<string, Guid> Users)> ProvisionTenantAsync(
        string code,
        IReadOnlyList<string> roleCodes,
        CancellationToken ct = default)
    {
        var tenantId = Guid.NewGuid();
        var tenant = TenantId.From(tenantId);
        var users = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var now = DateTimeOffset.UtcNow;

        await InTenantScopeAsync(tenantId, async sp =>
        {
            var db = sp.GetRequiredService<PlatformDbContext>();
            db.Tenants.Add(PlatformTenant.Create(tenantId, code, "شركة " + code, code + " Construction", "enterprise"));
            await db.SaveChangesAsync(ct);

            await sp.GetRequiredService<ITenantRoleProvisioner>().ProvisionTenantAsync(tenantId, ct);

            foreach (var roleCode in roleCodes)
            {
                var userId = Guid.NewGuid();
                var email = $"{roleCode}@{code}.isolation.test";
                var user = User.Create(userId, tenant, email, roleCode, roleCode);
                user.SetPassword("hashed_pw_placeholder", now);
                db.Users.Add(user);
                await db.SaveChangesAsync(ct);

                var role = await db.Roles.FirstAsync(r => r.TenantId == tenant && r.Code == roleCode, ct);
                db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), tenant, userId, role.Id, null, null, now, null));
                await db.SaveChangesAsync(ct);
                users[roleCode] = userId;
            }
        });

        foreach (var module in NonFoundationModuleCodes)
        {
            await InTenantScopeAsync(tenantId, async sp =>
            {
                var result = await sp.GetRequiredService<IEntitlementManagementService>().GrantOrUpdateAsync(
                    new GrantOrUpdateEntitlementCommand(
                        tenantId,
                        module,
                        EntitlementSource.Plan,
                        "enterprise",
                        EntitlementStatus.Active,
                        DateOnly.FromDateTime(now.UtcDateTime),
                        null),
                    ct);
                if (!result.IsSuccess)
                {
                    throw new InvalidOperationException(
                        $"Failed to grant module '{module}' to tenant '{code}': {result.Error?.Code} {result.Error?.Message}");
                }
            });
        }

        await InTenantScopeAsync(tenantId, async sp =>
        {
            var db = sp.GetRequiredService<PlatformDbContext>();
            (await db.Tenants.SingleAsync(t => t.Id == tenantId, ct)).Activate();
            await db.SaveChangesAsync(ct);
        });

        return (tenantId, users);
    }

    /// <summary>Creates an HttpClient carrying a real JWT access token for the specified tenant and user.</summary>
    public HttpClient CreateAuthenticatedClient(Guid tenantId, Guid userId, string? email = null)
    {
        using var scope = Factory.Services.CreateScope();
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(
            UserId.From(userId),
            TenantId.From(tenantId),
            email ?? $"{userId:N}@isolation.test",
            roles: Array.Empty<string>(),
            permissions: Array.Empty<string>());

        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Executes an action inside a fresh DI scope with the specified ambient tenant context.</summary>
    public async Task InTenantScopeAsync(Guid tenantId, Func<IServiceProvider, Task> action)
    {
        using var scope = Factory.Services.CreateScope();
        var setter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var _ = setter.BeginScope(TenantId.From(tenantId));
        await action(scope.ServiceProvider);
    }

    private async Task InitializeTestcontainerAsync()
    {
        _container = new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("construction_tenant_isolation")
            .WithUsername("postgres")
            .WithPassword("postgres_dev")
            .Build();
        await _container.StartAsync();

        AdminConnectionString = _container.GetConnectionString();
        AppConnectionString = ConnectionAs(AdminConnectionString, "app", "app_dev_pw");
        DispatcherConnectionString = ConnectionAs(AdminConnectionString, "cc_outbox_dispatcher", "dispatcher_dev_pw");

        var initSql = await File.ReadAllTextAsync(RepositoryFile("deploy/docker/initdb/01-roles-schemas.sql"));
        await ExecuteNonQueryAsync(AdminConnectionString, initSql);
    }

    private async Task InitializeLivePostgreSqlAsync()
    {
        var configuredAdmin = Environment.GetEnvironmentVariable("TENANT_ISOLATION_PG_ADMIN_CONNECTION");
        var maintenanceConnStr = string.IsNullOrWhiteSpace(configuredAdmin)
            ? DefaultLiveMaintenanceConnectionString
            : configuredAdmin;

        var appPassword = GetConfiguredPassword("TENANT_ISOLATION_PG_APP_PASSWORD", DefaultAppPassword);
        var dispatcherPassword = GetConfiguredPassword("TENANT_ISOLATION_PG_DISPATCHER_PASSWORD", DefaultDispatcherPassword);

        var maintenanceCsb = new NpgsqlConnectionStringBuilder(maintenanceConnStr);

        // Hard safety guard: maintenance connection must target only the explicitly allowed 'postgres' maintenance database.
        if (string.IsNullOrWhiteSpace(maintenanceCsb.Database))
        {
            maintenanceCsb.Database = "postgres";
        }
        else if (!string.Equals(maintenanceCsb.Database, "postgres", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Unsafe Live PostgreSQL configuration: TENANT_ISOLATION_PG_ADMIN_CONNECTION must target the 'postgres' maintenance database (found '{maintenanceCsb.Database}'). Never point it at 'construction', 'template0', 'template1', or an application database.");
        }

        _liveMaintenanceConnectionString = maintenanceCsb.ConnectionString;

        var dbName = $"{TempDatabasePrefix}{Guid.NewGuid():N}";
        try
        {
            await ExecuteNonQueryAsync(
                _liveMaintenanceConnectionString,
                $"""CREATE DATABASE "{dbName}";""");
        }
        catch (Exception ex) when (ex is NpgsqlException or PostgresException)
        {
            throw new InvalidOperationException(
                $"Failed to create dedicated live test database '{dbName}' using maintenance connection (Host={maintenanceCsb.Host}, Port={maintenanceCsb.Port}, Username={maintenanceCsb.Username}). Ensure PostgreSQL is running and the configured user has CREATEDB/superuser privileges, or set TENANT_ISOLATION_PG_ADMIN_CONNECTION.",
                ex);
        }

        _createdDatabaseName = dbName;
        _createdByThisFixture = true;

        var targetAdminCsb = new NpgsqlConnectionStringBuilder(_liveMaintenanceConnectionString)
        {
            Database = dbName
        };
        AdminConnectionString = targetAdminCsb.ConnectionString;
        AppConnectionString = ConnectionAs(AdminConnectionString, "app", appPassword);
        DispatcherConnectionString = ConnectionAs(AdminConnectionString, "cc_outbox_dispatcher", dispatcherPassword);

        try
        {
            await InitializeRolesAndSchemasIdempotentlyAsync(AdminConnectionString, appPassword, dispatcherPassword);
        }
        catch (Exception ex) when (ex is NpgsqlException or PostgresException)
        {
            throw new InvalidOperationException(
                $"Created temporary database '{dbName}' but failed to initialize roles/extensions/schemas. Ensure the admin role can create extensions (citext, pg_trgm, unaccent) and grant schema privileges to 'app' (NOSUPERUSER NOBYPASSRLS).",
                ex);
        }
    }

    private static async Task InitializeRolesAndSchemasIdempotentlyAsync(
        string connectionString,
        string appPassword,
        string dispatcherPassword)
    {
        var escapedAppPw = appPassword.Replace("'", "''", StringComparison.Ordinal);
        var escapedDispatcherPw = dispatcherPassword.Replace("'", "''", StringComparison.Ordinal);

        var sql = $"""
            DO $$
            DECLARE
              app_super boolean;
              app_bypass boolean;
            BEGIN
              IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'app') THEN
                CREATE ROLE app LOGIN PASSWORD '{escapedAppPw}' NOSUPERUSER NOBYPASSRLS;
              END IF;

              SELECT rolsuper, rolbypassrls INTO app_super, app_bypass
              FROM pg_roles WHERE rolname = 'app';
              IF app_super OR app_bypass THEN
                RAISE EXCEPTION 'Existing role "app" must have NOSUPERUSER and NOBYPASSRLS (found super=%, bypassrls=%).', app_super, app_bypass;
              END IF;

              IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cc_outbox_dispatcher') THEN
                CREATE ROLE cc_outbox_dispatcher LOGIN PASSWORD '{escapedDispatcherPw}' NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE;
              END IF;
            END $$;

            CREATE EXTENSION IF NOT EXISTS citext;
            CREATE EXTENSION IF NOT EXISTS pg_trgm;
            CREATE EXTENSION IF NOT EXISTS unaccent;

            DO $$
            DECLARE s text;
            BEGIN
              FOREACH s IN ARRAY ARRAY['platform','core','reporting','estimating','planning',
                'procurement','sourcing','cost','contracts','cash','subcontracts','docs',
                'closeout','intelligence']
              LOOP
                EXECUTE format('CREATE SCHEMA IF NOT EXISTS %I', s);
                EXECUTE format('GRANT USAGE ON SCHEMA %I TO app', s);
                EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app', s);
                EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT USAGE, SELECT ON SEQUENCES TO app', s);
              END LOOP;
            END $$;
            """;

        await ExecuteNonQueryAsync(connectionString, sql);
    }

    private static void EnsureSafeMigrationTarget(string adminConnectionString, bool isLivePostgreSql)
    {
        var csb = new NpgsqlConnectionStringBuilder(adminConnectionString);
        var dbName = csb.Database;

        if (string.IsNullOrWhiteSpace(dbName) || ProtectedDatabaseNames.Contains(dbName))
        {
            throw new InvalidOperationException(
                $"Refusing to run migrations against protected or unspecified database '{dbName}'.");
        }

        if (isLivePostgreSql && !dbName.StartsWith(TempDatabasePrefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Refusing to run live-mode migrations against non-fixture database '{dbName}'.");
        }
    }

    private static string GetConfiguredPassword(string envVarName, string defaultValue)
    {
        var value = Environment.GetEnvironmentVariable(envVarName);
        return string.IsNullOrWhiteSpace(value) ? defaultValue : value;
    }

    private static async Task DropCreatedLiveDatabaseAsync(string maintenanceConnectionString, string dbName)
    {
        if (!dbName.StartsWith(TempDatabasePrefix, StringComparison.Ordinal)
            || ProtectedDatabaseNames.Contains(dbName))
        {
            throw new InvalidOperationException($"Refusing to drop non-fixture or protected database '{dbName}'.");
        }

        await using var conn = new NpgsqlConnection(maintenanceConnectionString);
        await conn.OpenAsync();

        await using (var terminateCmd = new NpgsqlCommand(
            """
            SELECT pg_terminate_backend(pid)
            FROM pg_stat_activity
            WHERE datname = @dbName AND pid <> pg_backend_pid();
            """,
            conn))
        {
            terminateCmd.Parameters.AddWithValue("dbName", dbName);
            await terminateCmd.ExecuteNonQueryAsync();
        }

        await using var dropCmd = new NpgsqlCommand($"""DROP DATABASE IF EXISTS "{dbName}";""", conn);
        await dropCmd.ExecuteNonQueryAsync();
    }

    private async Task MigrateAllModulesAsync()
    {
        var tenant = new SettableTenantContext();

        // Same deployment order as GoldenFixture: Platform first, then business modules.
        await MigrateAsync(new PlatformDbContext(Options<PlatformDbContext>(PlatformDbContext.Schema), tenant));
        await MigrateAsync(new CoreDbContext(Options<CoreDbContext>(CoreDbContext.Schema), tenant));
        await MigrateAsync(new CostDbContext(Options<CostDbContext>(CostDbContext.Schema), tenant));
        await MigrateAsync(new PlanningDbContext(Options<PlanningDbContext>(PlanningDbContext.Schema), tenant));
        await MigrateAsync(new ProcurementDbContext(Options<ProcurementDbContext>(ProcurementDbContext.Schema), tenant));
        await MigrateAsync(new CashDbContext(Options<CashDbContext>(CashDbContext.Schema), tenant));
        await MigrateAsync(new ReportingDbContext(Options<ReportingDbContext>(ReportingDbContext.Schema), tenant));
        await MigrateAsync(new DocsDbContext(Options<DocsDbContext>(DocsDbContext.Schema), tenant));
        await MigrateAsync(new ContractsDbContext(Options<ContractsDbContext>(ContractsDbContext.Schema), tenant));
        await MigrateAsync(new CloseoutDbContext(Options<CloseoutDbContext>(CloseoutDbContext.Schema), tenant));
    }

    private static async Task MigrateAsync(DbContext context)
    {
        await using (context)
        {
            await context.Database.MigrateAsync();
        }
    }

    private DbContextOptions<TContext> Options<TContext>(string schema)
        where TContext : DbContext =>
        new DbContextOptionsBuilder<TContext>()
            .UseNpgsql(AdminConnectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", schema))
            .UseSnakeCaseNamingConvention()
            .Options;

    private WebApplicationFactory<Program> CreateHostFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Default", AppConnectionString);
            builder.UseSetting("ConnectionStrings:OutboxDispatcher", DispatcherConnectionString);
            builder.UseSetting("Modules:Reporting", "true");
            builder.UseSetting("CoreApi:BaseAddress", "http://localhost");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = AppConnectionString,
                    ["ConnectionStrings:OutboxDispatcher"] = DispatcherConnectionString,
                    ["Modules:Reporting"] = "true"
                }));

            builder.ConfigureTestServices(services =>
            {
                var configuration = new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:Default"] = AppConnectionString,
                        ["Modules:Reporting"] = "true"
                    })
                    .Build();
                services.AddPlatformWorkerJobs(configuration, allowInMemoryStores: true);
                services.RemoveAll<IProcessedEventStore>();
                services.AddSingleton<IProcessedEventStore>(_ => new DbProcessedEventStore(
                    _ => Task.FromResult<DbConnection>(new NpgsqlConnection(AppConnectionString)),
                    transactionBegun: SingleContextTransactionGuardInterceptor.ForgetPreviousOwner));
                services.AddHttpClient("procurement.core_party_api")
                    .ConfigurePrimaryHttpMessageHandler(sp =>
                        ((Microsoft.AspNetCore.TestHost.TestServer)sp.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()).CreateHandler());
            });
        });

    private static string ConnectionAs(string baseConnectionString, string user, string password) =>
        new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Username = user,
            Password = password
        }.ConnectionString;

    private static async Task ExecuteNonQueryAsync(string connectionString, string sql)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private static string RepositoryFile(string relativePath)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException($"Could not find '{relativePath}' above '{AppContext.BaseDirectory}'.");
    }
}

[CollectionDefinition(Name)]
public sealed class TenantIsolationTestGroup : ICollectionFixture<TenantIsolationFixture>
{
    public const string Name = "tenant-isolation";
}
