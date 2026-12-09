using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Construction.Procurement.Integration.Tests;

/// <summary>
/// An empty PostgreSQL database for the run, carrying the real Core, Platform and Procurement
/// migrations. It is dropped afterwards, so every assertion starts from an empty schema.
/// </summary>
public sealed class ProcurementPostgresFixture : IAsyncLifetime
{
    private const string BootstrapSql = """
        CREATE EXTENSION IF NOT EXISTS citext;
        CREATE EXTENSION IF NOT EXISTS pg_trgm;

        DO $$
        DECLARE s text;
        BEGIN
          FOREACH s IN ARRAY ARRAY['platform','procurement','core']
          LOOP
            EXECUTE format('CREATE SCHEMA IF NOT EXISTS %I', s);
            EXECUTE format('GRANT USAGE ON SCHEMA %I TO app', s);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app', s);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT USAGE, SELECT ON SEQUENCES TO app', s);
          END LOOP;
        END $$;
        """;

    public bool Enabled { get; private set; }

    public string DatabaseName { get; } = "proc_it_" + Guid.NewGuid().ToString("N")[^8..];

    public string ConnectionString { get; private set; } = string.Empty;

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

        await using (var maintenance = new NpgsqlConnection(admin.ConnectionString))
        {
            await maintenance.OpenAsync();
            await using var create = maintenance.CreateCommand();
            create.CommandText = $"CREATE DATABASE {DatabaseName};";
            await create.ExecuteNonQueryAsync();
        }

        ConnectionString = WithDatabase(admin, DatabaseName);

        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await using var bootstrap = connection.CreateCommand();
            bootstrap.CommandText = BootstrapSql;
            await bootstrap.ExecuteNonQueryAsync();
        }

        var tenantContext = new SettableTenantContext();

        await using (var core = new CoreDbContext(
            Options<CoreDbContext>(CoreDbContext.Schema), tenantContext))
        {
            await core.Database.MigrateAsync();
        }

        await using (var platform = new PlatformDbContext(
            Options<PlatformDbContext>(PlatformDbContext.Schema), tenantContext))
        {
            await platform.Database.MigrateAsync();
        }

        await using (var procurement = new ProcurementDbContext(
            Options<ProcurementDbContext>(ProcurementDbContext.Schema), tenantContext))
        {
            await procurement.Database.MigrateAsync();
        }

        NpgsqlConnection.ClearAllPools();
    }

    public Task DisposeAsync()
    {
        if (!Enabled)
        {
            return Task.CompletedTask;
        }

        return DropAsync();
    }

    public DbContextOptions<TContext> Options<TContext>(string schema)
        where TContext : DbContext =>
        new DbContextOptionsBuilder<TContext>()
            .UseNpgsql(
                ConnectionString,
                npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", schema))
            .UseSnakeCaseNamingConvention()
            .Options;

    private async Task DropAsync()
    {
        var admin = new NpgsqlConnectionStringBuilder(ConnectionString) { Database = "postgres" };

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
}
