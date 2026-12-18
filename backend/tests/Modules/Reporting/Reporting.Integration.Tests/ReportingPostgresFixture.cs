using Construction.Core.Core.Domain.Parties;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Infrastructure.Persistence;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Identity;
using Construction.Procurement.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Entitlements;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Reporting.Integration.Tests;

/// <summary>
/// A real PostgreSQL database, created empty for this run and dropped afterwards, with the
/// Platform, Core, Cost and Reporting migrations applied. The reporting HTTP tests read the real
/// Cost ledger, approval table and project access data through the API host.
/// </summary>
public sealed class ReportingPostgresFixture : IAsyncLifetime
{
    private const string BootstrapSql = """
        CREATE EXTENSION IF NOT EXISTS citext;
        CREATE EXTENSION IF NOT EXISTS pg_trgm;

        DO $$
        DECLARE s text;
        BEGIN
          FOREACH s IN ARRAY ARRAY['platform','core','cost','cash','contracts','procurement','reporting']
          LOOP
            EXECUTE format('CREATE SCHEMA IF NOT EXISTS %I', s);
            EXECUTE format('GRANT USAGE ON SCHEMA %I TO app', s);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app', s);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT USAGE, SELECT ON SEQUENCES TO app', s);
          END LOOP;
        END $$;
        """;

    public bool Enabled { get; private set; }

    public string DatabaseName { get; } = "reporting_it_" + Guid.NewGuid().ToString("N")[^8..];

    public string AdminConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        Enabled = string.Equals(
            Environment.GetEnvironmentVariable("INTEGRATION_TESTS_ENABLED"),
            "true",
            StringComparison.OrdinalIgnoreCase);

        if (!Enabled)
        {
            return;
        }

        var admin = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("COST_PG_ADMIN")
            ?? "Host=127.0.0.1;Port=5432;Username=postgres;Password=postgres_dev")
        {
            Database = "postgres"
        };

        AdminConnectionString = WithDatabase(admin, DatabaseName);

        await using (var maintenance = new NpgsqlConnection(admin.ConnectionString))
        {
            await maintenance.OpenAsync();
            await using var create = maintenance.CreateCommand();
            create.CommandText = $"CREATE DATABASE {DatabaseName};";
            await create.ExecuteNonQueryAsync();
        }

        await using (var connection = new NpgsqlConnection(AdminConnectionString))
        {
            await connection.OpenAsync();
            await using var bootstrap = connection.CreateCommand();
            bootstrap.CommandText = BootstrapSql;
            await bootstrap.ExecuteNonQueryAsync();
        }

        var tenantContext = new SettableTenantContext();

        await MigrateAsync<PlatformDbContext>(PlatformDbContext.Schema, tenantContext);
        await MigrateAsync<CoreDbContext>(CoreDbContext.Schema, tenantContext);
        await MigrateAsync<CostDbContext>(CostDbContext.Schema, tenantContext);
        await MigrateAsync<CashDbContext>(CashDbContext.Schema, tenantContext);
        await MigrateAsync<ContractsDbContext>(ContractsDbContext.Schema, tenantContext);
        await MigrateAsync<ProcurementDbContext>(ProcurementDbContext.Schema, tenantContext);
        await MigrateAsync<ReportingDbContext>(ReportingDbContext.Schema, tenantContext);

        // The extensions were created on an already-open connection, whose type catalogue was loaded
        // before they existed; pooled connections keep that stale catalogue, so start clean.
        NpgsqlConnection.ClearAllPools();
    }

    public Task DisposeAsync()
    {
        if (!Enabled)
        {
            return Task.CompletedTask;
        }

        NpgsqlConnection.ClearAllPools();
        return DropAsync();
    }

    /// <summary>
    /// Provisions a tenant through the product's own services (tenant row, roles, user, entitlements,
    /// activation), creates one Core project and returns a real access token for the requested role.
    /// </summary>
    public async Task<(Guid TenantId, Guid UserId, string Token, Guid ProjectId)> SeedTenantAsync(
        IServiceProvider services, string roleCode, params string[] expectedPermissions)
    {
        var tenantId = Guid.NewGuid();
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        using (var scope = services.CreateScope())
        {
            var setter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();

            db.Tenants.Add(Tenant.Create(tenantId, "t-" + tenantId.ToString("N")[..8], "شركة", "Company", "growth"));
            await db.SaveChangesAsync();

            using var tenantScope = setter.BeginScope(tenantIdVo);

            db.TenantModuleEntitlements.Add(TenantModuleEntitlement.Create(
                Guid.NewGuid(),
                tenantIdVo,
                "reporting_basic",
                EntitlementSource.Plan,
                "growth",
                EntitlementStatus.Active,
                DateOnly.FromDateTime(now.UtcDateTime),
                endsOn: null,
                now));
            await db.SaveChangesAsync();

            var provisioned = await scope.ServiceProvider
                .GetRequiredService<ITenantRoleProvisioner>()
                .ProvisionTenantAsync(tenantId);
            Assert.NotNull(provisioned);

            var user = User.Create(userId, tenantIdVo, $"u-{userId:N}@acme.test", "مستخدم", "User");
            user.SetPassword("hashed_pw", now);
            db.Users.Add(user);
            await db.SaveChangesAsync();

            var role = await db.Roles.FirstAsync(
                item => item.TenantId == tenantIdVo && item.Code == roleCode);
            db.UserRoles.Add(UserRole.Create(
                Guid.NewGuid(), tenantIdVo, userId, role.Id, null, null, now, null));
            await db.SaveChangesAsync();

            if (expectedPermissions.Length > 0)
            {
                var granted = await db.RolePermissions
                    .Where(grant => grant.TenantId == tenantIdVo && grant.RoleId == role.Id)
                    .Join(db.Permissions, grant => grant.PermissionId, permission => permission.Id,
                        (_, permission) => permission.Code)
                    .ToListAsync();

                foreach (var code in expectedPermissions)
                {
                    Assert.Contains(code, granted);
                }
            }
        }

        foreach (var module in new[] { "cost", "reporting_basic" })
        {
            using var entitlementScope = services.CreateScope();
            entitlementScope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantIdVo);
            var entitlements = entitlementScope.ServiceProvider
                .GetRequiredService<IEntitlementManagementService>();
            var granted = await entitlements.GrantOrUpdateAsync(new GrantOrUpdateEntitlementCommand(
                tenantId,
                module,
                EntitlementSource.Plan,
                "growth",
                EntitlementStatus.Active,
                DateOnly.FromDateTime(now.UtcDateTime),
                null));
            Assert.True(granted.IsSuccess, granted.IsSuccess ? string.Empty : granted.Error.Code);
        }

        using (var activationScope = services.CreateScope())
        {
            var db = activationScope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var tenant = await db.Tenants.SingleAsync(item => item.Id == tenantId);
            tenant.Activate();
            await db.SaveChangesAsync();
        }

        using var tokenScope = services.CreateScope();
        var token = tokenScope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(
            UserId.From(userId), tenantIdVo, $"u-{userId:N}@acme.test",
            roles: Array.Empty<string>(), permissions: Array.Empty<string>());

        var projectId = await SeedProjectAsync(tenantIdVo);

        return (tenantId, userId, token, projectId);
    }

    public static async Task AddProjectMemberAsync(
        IServiceProvider services, Guid tenantId, Guid projectId, Guid actorId, Guid userId)
    {
        await using var scope = services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .BeginScope(TenantId.From(tenantId));
        var members = scope.ServiceProvider.GetRequiredService<IProjectMembershipService>();
        var added = await members.AddMemberAsync(
            tenantId, projectId, actorId, new AddProjectMemberRequest(userId));
        Assert.True(added.IsSuccess, added.IsSuccess ? string.Empty : added.Error.Code);
    }

    private async Task<Guid> SeedProjectAsync(TenantId tenant)
    {
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(tenant);

        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(AdminConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var db = new CoreDbContext(options, tenantContext);

        var clientPartyId = Guid.CreateVersion7();
        db.Parties.Add(Party.Create(
            clientPartyId,
            tenant,
            "PTY-" + clientPartyId.ToString("N")[^8..],
            PartyKind.Company,
            "client party",
            "EG",
            requiresReview: false,
            nameAr: "طرف عميل",
            nameEn: "Client party"));

        var projectId = Guid.CreateVersion7();
        db.Projects.Add(Project.Create(
            projectId,
            tenant,
            "PRJ-" + projectId.ToString("N")[^8..],
            "مشروع تقارير",
            ProjectType.Commercial,
            "SAR",
            nameEn: "Reporting project",
            clientPartyId: clientPartyId,
            plannedStartDate: new DateOnly(2026, 1, 1),
            plannedEndDate: new DateOnly(2026, 12, 31)));

        await db.SaveChangesAsync();
        return projectId;
    }

    private async Task MigrateAsync<TContext>(string schema, SettableTenantContext tenantContext)
        where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>()
            .UseNpgsql(
                AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var db = (TContext)Activator.CreateInstance(typeof(TContext), options, tenantContext)!;
        await db.Database.MigrateAsync();
    }

    private async Task DropAsync()
    {
        var admin = new NpgsqlConnectionStringBuilder(AdminConnectionString)
        {
            Database = "postgres"
        };

        await using var connection = new NpgsqlConnection(admin.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE IF EXISTS {DatabaseName} WITH (FORCE);";
        await command.ExecuteNonQueryAsync();
    }

    private static string WithDatabase(NpgsqlConnectionStringBuilder builder, string database)
    {
        var copy = new NpgsqlConnectionStringBuilder(builder.ConnectionString) { Database = database };
        return copy.ConnectionString;
    }

    /// <summary>Connection string for the application role pointed at the isolated database.</summary>
    public NpgsqlConnectionStringBuilder AppBuilder()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable("ConnectionStrings__Default");

        var builder = fromEnvironment is null
            ? new NpgsqlConnectionStringBuilder(
                "Host=127.0.0.1;Port=5432;Username=app;Password=app_dev_pw")
            : new NpgsqlConnectionStringBuilder(fromEnvironment);

        builder.Database = DatabaseName;
        return builder;
    }
}
