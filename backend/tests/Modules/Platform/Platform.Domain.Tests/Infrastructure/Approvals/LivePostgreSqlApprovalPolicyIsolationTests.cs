using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Platform.Domain.Tests.Infrastructure.Approvals;

/// <summary>
/// PLT-208 tenant-isolation proof for <c>platform.approval_policies</c>, run as the application role
/// (<c>app</c>, NOSUPERUSER NOBYPASSRLS) with the same session GUC the application's connection
/// interceptor sets (<c>app.tenant_id</c>). Two tenants may own the same policy code and shape; neither
/// role may read or write the other tenant's row.
/// </summary>
public sealed class LivePostgreSqlApprovalPolicyIsolationTests : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string _adminConnectionString = default!;
    private string _appConnectionString = default!;
    private readonly string _databaseName = "appr_it_" + Guid.NewGuid().ToString("N")[^8..];

    public async Task InitializeAsync()
    {
        var custom = Environment.GetEnvironmentVariable("BONYAN_TEST_PG_ADMIN_CONN")
            ?? Environment.GetEnvironmentVariable("COST_PG_ADMIN");
        var serverConnectionString = custom;

        if (string.IsNullOrWhiteSpace(serverConnectionString))
        {
            try
            {
                _container = new PostgreSqlBuilder("postgres:17-alpine")
                    .WithDatabase("bonyan_approvals_test")
                    .WithUsername("postgres")
                    .WithPassword("postgres")
                    .Build();
                await _container.StartAsync();
                serverConnectionString = _container.GetConnectionString();
            }
            catch
            {
                _container = null;
                serverConnectionString = "Host=127.0.0.1;Port=5432;Username=postgres;Password=postgres_dev";
            }
        }

        var admin = new NpgsqlConnectionStringBuilder(serverConnectionString) { Database = "postgres" };
        await using (var maintenance = new NpgsqlConnection(admin.ConnectionString))
        {
            await maintenance.OpenAsync();
            await using var create = maintenance.CreateCommand();
            create.CommandText = $"CREATE DATABASE {_databaseName};";
            await create.ExecuteNonQueryAsync();
        }

        _adminConnectionString = new NpgsqlConnectionStringBuilder(serverConnectionString)
        {
            Database = _databaseName
        }.ConnectionString;

        await using (var bootstrap = new NpgsqlConnection(_adminConnectionString))
        {
            await bootstrap.OpenAsync();
            await using var prepare = bootstrap.CreateCommand();
            prepare.CommandText = """
                CREATE EXTENSION IF NOT EXISTS citext;
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'app') THEN
                        CREATE ROLE app LOGIN PASSWORD 'app_dev_pw' NOSUPERUSER NOBYPASSRLS;
                    ELSE
                        ALTER ROLE app WITH LOGIN PASSWORD 'app_dev_pw' NOSUPERUSER NOBYPASSRLS;
                    END IF;
                END $$;
                """;
            await prepare.ExecuteNonQueryAsync();
            NpgsqlConnection.ClearPool(bootstrap);
        }

        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(
                _adminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        await using (var db = new PlatformDbContext(options, new SettableTenantContext()))
        {
            await db.Database.MigrateAsync();
        }

        // Least privilege for the application role: DML on the approval policy tables and nothing
        // else. RLS (not a missing GRANT) must be what stops a cross-tenant insert.
        await using (var grants = new NpgsqlConnection(_adminConnectionString))
        {
            await grants.OpenAsync();
            await using var command = grants.CreateCommand();
            command.CommandText = """
                GRANT USAGE ON SCHEMA platform TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON platform.approval_policies TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON platform.approval_policy_steps TO app;
                """;
            await command.ExecuteNonQueryAsync();
        }

        _appConnectionString = new NpgsqlConnectionStringBuilder(_adminConnectionString)
        {
            Username = "app",
            Password = "app_dev_pw"
        }.ConnectionString;
    }

    public async Task DisposeAsync()
    {
        var admin = new NpgsqlConnectionStringBuilder(_adminConnectionString) { Database = "postgres" };
        await using var connection = new NpgsqlConnection(admin.ConnectionString);
        await connection.OpenAsync();
        await using var drop = connection.CreateCommand();
        drop.CommandText = $"DROP DATABASE IF EXISTS {_databaseName} WITH (FORCE);";
        await drop.ExecuteNonQueryAsync();

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    [Fact]
    public async Task AppRole_SeesOnlyThePolicyOfTheSessionTenant()
    {
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        await using var dataSource = new NpgsqlDataSourceBuilder(_adminConnectionString).Build();
        await SeedPolicyAsync(dataSource, first, "budget-standard");
        await SeedPolicyAsync(dataSource, second, "budget-standard");

        Assert.Equal(["budget-standard"], await CodesAsAppAsync(first));
        Assert.Equal(["budget-standard"], await CodesAsAppAsync(second));
    }

    [Fact]
    public async Task AppRole_CannotInsertAPolicyForAnotherTenant()
    {
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => SeedPolicyAsync(AppDataSource(), first, "budget-standard", targetTenant: second));

        Assert.Equal("42501", error.SqlState);
        Assert.Contains("row-level security", error.MessageText, StringComparison.OrdinalIgnoreCase);
    }

    private NpgsqlDataSource AppDataSource() =>
        new NpgsqlDataSourceBuilder(_appConnectionString).Build();

    private async Task<IReadOnlyList<string>> CodesAsAppAsync(Guid tenantId)
    {
        await using var dataSource = AppDataSource();
        await using var connection = await dataSource.OpenConnectionAsync();
        await SetTenantAsync(connection, tenantId);

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT code FROM platform.approval_policies ORDER BY code;";
        var codes = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            codes.Add(reader.GetString(0));
        }

        return codes;
    }

    private static async Task SeedPolicyAsync(
        NpgsqlDataSource dataSource,
        Guid sessionTenant,
        string code,
        Guid? targetTenant = null)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await SetTenantAsync(connection, sessionTenant);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO platform.approval_policies
                (id, tenant_id, code, record_type, min_amount, max_amount, currency, project_id, trade,
                 priority, is_active, effective_from, effective_to, version)
            VALUES (@id, @tenant, @code, 'cost.budget', 0, NULL, 'SAR', NULL, NULL,
                    10, true, DATE '2020-01-01', NULL, 1);
            """;
        command.Parameters.Add(new NpgsqlParameter("id", Guid.CreateVersion7()));
        command.Parameters.Add(new NpgsqlParameter("tenant", targetTenant ?? sessionTenant));
        command.Parameters.Add(new NpgsqlParameter("code", code));
        await command.ExecuteNonQueryAsync();
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, Guid tenantId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
        command.Parameters.Add(new NpgsqlParameter("tenantId", tenantId.ToString()));
        await command.ExecuteNonQueryAsync();
    }
}
