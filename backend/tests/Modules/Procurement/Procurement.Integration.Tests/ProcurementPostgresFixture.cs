using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Construction.Procurement.Integration.Tests;

/// <summary>
/// Creates an isolated PostgreSQL database for each test class, applies all Platform + Procurement
/// migrations and drops the database on dispose. Runs only when INTEGRATION_TESTS_ENABLED=true.
/// </summary>
public sealed class ProcurementPostgresFixture : IAsyncLifetime
{
    private const string BootstrapSql = """
        CREATE EXTENSION IF NOT EXISTS citext;
        CREATE EXTENSION IF NOT EXISTS pg_trgm;

        DO $$
        BEGIN
          IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'app') THEN
            BEGIN
              CREATE ROLE app LOGIN PASSWORD 'app_dev_pw' NOSUPERUSER NOBYPASSRLS;
            EXCEPTION WHEN duplicate_object OR unique_violation THEN NULL;
            END;
          END IF;
        END $$;

        DO $$
        DECLARE s text;
        BEGIN
          FOREACH s IN ARRAY ARRAY['platform', 'procurement']
          LOOP
            EXECUTE format('CREATE SCHEMA IF NOT EXISTS %I', s);
            EXECUTE format('GRANT USAGE ON SCHEMA %I TO app', s);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app', s);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT USAGE, SELECT ON SEQUENCES TO app', s);
          END LOOP;
        END $$;
        """;

    public bool Enabled { get; private set; }
    public string DatabaseName { get; } = "procurement_it_" + Guid.NewGuid().ToString("N")[^8..];
    public string AdminConnectionString { get; private set; } = string.Empty;
    public string AppConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        Enabled = string.Equals(
            Environment.GetEnvironmentVariable("INTEGRATION_TESTS_ENABLED"),
            "true",
            StringComparison.OrdinalIgnoreCase);

        if (!Enabled) return;

        var adminBase = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("PROCUREMENT_PG_ADMIN")
            ?? Environment.GetEnvironmentVariable("PLATFORM_PG_ADMIN")
            ?? Environment.GetEnvironmentVariable("COST_PG_ADMIN")
            ?? "Host=127.0.0.1;Port=5432;Username=postgres;Password=postgres_dev")
        { Database = "postgres" };

        AdminConnectionString = new NpgsqlConnectionStringBuilder(adminBase.ConnectionString)
        { Database = DatabaseName }.ConnectionString;

        await using (var maintenance = new NpgsqlConnection(adminBase.ConnectionString))
        {
            await maintenance.OpenAsync();
            await using var create = maintenance.CreateCommand();
            create.CommandText = $"CREATE DATABASE \"{DatabaseName}\";";
            await create.ExecuteNonQueryAsync();
        }

        await using (var conn = new NpgsqlConnection(AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var bootstrap = conn.CreateCommand();
            bootstrap.CommandText = BootstrapSql;
            await bootstrap.ExecuteNonQueryAsync();
        }

        var platformOptions = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var platformDb = new PlatformDbContext(platformOptions, new SettableTenantContext()))
        {
            await platformDb.Database.MigrateAsync();
        }

        var procurementOptions = new DbContextOptionsBuilder<ProcurementDbContext>()
            .UseNpgsql(AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", ProcurementDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var procurementDb = new ProcurementDbContext(procurementOptions, new SettableTenantContext()))
        {
            await procurementDb.Database.MigrateAsync();
        }

        AppConnectionString = new NpgsqlConnectionStringBuilder(AdminConnectionString)
        {
            Username = "app",
            Password = "app_dev_pw"
        }.ConnectionString;

        NpgsqlConnection.ClearAllPools();
    }

    public Task DisposeAsync() => Enabled ? DropAsync() : Task.CompletedTask;

    private async Task DropAsync()
    {
        var admin = new NpgsqlConnectionStringBuilder(AdminConnectionString) { Database = "postgres" };
        await using var conn = new NpgsqlConnection(admin.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"DROP DATABASE IF EXISTS \"{DatabaseName}\" WITH (FORCE);";
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<NpgsqlConnection> OpenAdminAsync()
    {
        var conn = new NpgsqlConnection(AdminConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    public async Task<NpgsqlConnection> OpenAppAsync(string? tenantId = null)
    {
        var conn = new NpgsqlConnection(AppConnectionString);
        await conn.OpenAsync();
        if (tenantId is not null)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT set_config('app.tenant_id', @tenant, false);";
            cmd.Parameters.AddWithValue("tenant", tenantId);
            await cmd.ExecuteNonQueryAsync();
        }
        return conn;
    }
}
