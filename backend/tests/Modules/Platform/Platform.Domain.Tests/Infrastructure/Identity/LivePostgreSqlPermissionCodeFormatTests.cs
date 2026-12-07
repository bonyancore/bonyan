using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Platform.Domain.Tests.Infrastructure.Identity;

/// <summary>
/// PLT-107 permission-code format: the catalogue allows three-segment codes
/// (<c>core.party.unblock_owner_executive</c>) and role-scoped four-segment codes
/// (<c>core.party.unblock.owner_executive</c>), and nothing wider. Also proves that the rollback of
/// <c>AllowRoleScopedPermissionCodes</c> is refused while a four-segment code exists, and succeeds once
/// none does — instead of failing halfway with a bare 23514.
/// </summary>
public sealed class LivePostgreSqlPermissionCodeFormatTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261204120000_AddModuleCatalogueAndEntitlements";

    private PostgreSqlContainer? _container;
    private string _adminConnectionString = default!;
    private readonly string _databaseName = "perm_it_" + Guid.NewGuid().ToString("N")[^8..];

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
                    .WithDatabase("bonyan_permissions_test")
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
            await using var prerequisites = bootstrap.CreateCommand();
            prerequisites.CommandText = """
                CREATE EXTENSION IF NOT EXISTS citext;
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'app') THEN
                        CREATE ROLE app LOGIN PASSWORD 'app_dev_pw' NOSUPERUSER NOBYPASSRLS;
                    END IF;
                END $$;
                """;
            await prerequisites.ExecuteNonQueryAsync();
        }

        await using var db = CreateContext();
        await db.Database.MigrateAsync();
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
    public async Task Constraint_AcceptsThreeAndFourSegmentCodes()
    {
        await InsertAsync("core.party.legacy_form");
        await InsertAsync("core.party.role.scoped");

        var codes = await CodesAsync();
        Assert.Contains("core.party.legacy_form", codes);
        Assert.Contains("core.party.role.scoped", codes);
        // the catalogue seed itself carries a role-scoped code, which is what the old constraint refused
        Assert.Contains("core.party.unblock.owner_executive", codes);
    }

    [Fact]
    public async Task Constraint_RejectsCodesNarrowerOrWiderThanThreeToFourSegments()
    {
        var shortCode = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync("core.party"));
        Assert.Equal("23514", shortCode.SqlState);
        Assert.Contains("ck_permissions_code_format", shortCode.ConstraintName ?? shortCode.MessageText);

        var wideCode = await Assert.ThrowsAsync<PostgresException>(
            () => InsertAsync("core.party.unblock.owner.executive"));
        Assert.Equal("23514", wideCode.SqlState);

        var upperCase = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync("core.Party.Unblock"));
        Assert.Equal("23514", upperCase.SqlState);
    }

    [Fact]
    public async Task Downgrade_IsRefusedWhileARoleScopedCodeExists()
    {
        await InsertAsync("core.party.role.downgrade");

        await using var db = CreateContext();
        var error = await Assert.ThrowsAnyAsync<Exception>(
            () => db.GetService<IMigrator>().MigrateAsync(PreviousMigration));

        Assert.Contains("Cannot downgrade AllowRoleScopedPermissionCodes", Flatten(error), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Downgrade_SucceedsAfterRoleScopedCodesAreRemoved()
    {
        await DeleteRoleScopedCodesAsync();

        await using (var db = CreateContext())
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertAsync("core.party.role.scoped"));
        Assert.Equal("23514", error.SqlState);

        await InsertAsync("core.party.legacy_form");
    }

    private PlatformDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(
                _adminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new PlatformDbContext(options, new SettableTenantContext());
    }

    private async Task InsertAsync(string code)
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO platform.permissions (code, module, resource, action, name_ar, name_en, description)
            VALUES (@code, 'core', 'party', 'unblock', 'سماح', 'Allow', 'Regression fixture');
            """;
        command.Parameters.Add(new NpgsqlParameter("code", code));
        await command.ExecuteNonQueryAsync();
    }

    private async Task DeleteRoleScopedCodesAsync()
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = @"DELETE FROM platform.permissions WHERE code ~ '^[a-z_]+(\.[a-z_]+){3}$';";
        await command.ExecuteNonQueryAsync();
    }

    private async Task<IReadOnlyList<string>> CodesAsync()
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT code FROM platform.permissions;";
        var codes = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            codes.Add(reader.GetString(0));
        }

        return codes;
    }

    private static string Flatten(Exception? error)
    {
        var messages = new List<string>();
        for (var current = error; current is not null; current = current.InnerException)
        {
            messages.Add(current.Message);
        }

        return string.Join(" | ", messages);
    }
}
