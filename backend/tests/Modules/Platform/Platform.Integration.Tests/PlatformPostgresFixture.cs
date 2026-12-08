using Construction.Platform.Infrastructure.Persistence;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests;

/// <summary>
/// A real PostgreSQL database created empty for this run and dropped afterwards, migrated with the
/// module's own migrations, so the outbox claim recipe runs against the schema a deployment gets
/// instead of an in-memory stand-in (PLT-205: <c>FOR UPDATE SKIP LOCKED</c> cannot be proven without
/// a server that actually takes row locks).
/// </summary>
public sealed class PlatformPostgresFixture : IAsyncLifetime
{
    private const string BootstrapSql = """
        CREATE EXTENSION IF NOT EXISTS citext;
        CREATE EXTENSION IF NOT EXISTS pg_trgm;

        DO $$
        DECLARE s text;
        BEGIN
          FOREACH s IN ARRAY ARRAY['platform']
          LOOP
            EXECUTE format('CREATE SCHEMA IF NOT EXISTS %I', s);
            EXECUTE format('GRANT USAGE ON SCHEMA %I TO app', s);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app', s);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT USAGE, SELECT ON SEQUENCES TO app', s);
          END LOOP;
        END $$;
        """;

    public bool Enabled { get; private set; }

    public string DatabaseName { get; } = "plt_it_" + Guid.NewGuid().ToString("N")[^8..];

    public string AdminConnectionString { get; private set; } = string.Empty;

    /// <summary>
    /// The RLS-enforced application role on the same database. Used where the test must prove tenant
    /// isolation rather than bypass it (a superuser ignores row-level security).
    /// </summary>
    public string AppConnectionString { get; private set; } = string.Empty;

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
            Environment.GetEnvironmentVariable("PLATFORM_PG_ADMIN")
            ?? Environment.GetEnvironmentVariable("COST_PG_ADMIN")
            ?? "Host=127.0.0.1;Port=5432;Username=postgres;Password=postgres_dev")
        {
            Database = "postgres"
        };

        AdminConnectionString = new NpgsqlConnectionStringBuilder(admin.ConnectionString)
        {
            Database = DatabaseName
        }.ConnectionString;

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

        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(
                AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        await using (var db = new PlatformDbContext(options, new SettableTenantContext()))
        {
            await db.Database.MigrateAsync();
        }

        AppConnectionString = new NpgsqlConnectionStringBuilder(AdminConnectionString)
        {
            Username = Environment.GetEnvironmentVariable("COST_PG_APP_USERNAME") ?? "app",
            Password = Environment.GetEnvironmentVariable("COST_PG_APP_PASSWORD") ?? "app_dev_pw"
        }.ConnectionString;

        // The extensions are created on an already-open connection whose type catalogue predates them.
        NpgsqlConnection.ClearAllPools();
    }

    public Task DisposeAsync() => Enabled ? DropAsync() : Task.CompletedTask;

    private async Task DropAsync()
    {
        var admin = new NpgsqlConnectionStringBuilder(AdminConnectionString) { Database = "postgres" };

        await using var connection = new NpgsqlConnection(admin.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE IF EXISTS {DatabaseName} WITH (FORCE);";
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Opens a connection the repository can hand to its recipe, on the same database the migrations
    /// just shaped. The owner role is used so the test exercises the claim query itself rather than
    /// the tenant policy the dispatcher role exists for.
    /// </summary>
    public async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(AdminConnectionString);
        await connection.OpenAsync();
        return connection;
    }
}
