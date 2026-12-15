using System.Data.Common;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Infrastructure.NumberSeries;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Platform.Domain.Tests.Infrastructure.NumberSeries;

/// <summary>
/// Regression suite for the number-series defaults (PLT-206): the seeding statement must be valid
/// PostgreSQL and idempotent per tenant. A botched merge left a duplicated <c>'PRJ'</c> row without
/// its separating comma, so <c>EnsureDefaultsAsync</c> failed with
/// <c>42601: syntax error at or near "("</c> and took every budget submit (which allocates <c>BUD-</c>)
/// down with it — on a freshly migrated database only, which is why CI never saw it.
/// </summary>
public sealed class LivePostgreSqlNumberSeriesTests : IAsyncLifetime
{
    // The seed holds 24 rows: PLN_BL, PO, PR, VO, PA, PAY, RFQ, GRN, INV, NCR, RFI, TN, EST, SUB, VAL, TASK,
    // IMP, BUD, PRJ, PTY, MAT, PLN_PE, PLN_SR and PLN_DR. PAY is the payment-batch series (PRC-411).
    private const int DefaultSeriesCount = 24;

    private PostgreSqlContainer? _container;
    private NpgsqlDataSource _dataSource = default!;
    private string _adminConnectionString = default!;
    private readonly string _databaseName = "ns_it_" + Guid.NewGuid().ToString("N")[^8..];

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
                    .WithDatabase("bonyan_numberseries_test")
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
            // The platform migrations refuse to run before the application role exists (RLS guard),
            // so provisioning mirrors what a deployment does.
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

        _dataSource = new NpgsqlDataSourceBuilder(_adminConnectionString).Build();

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
    }

    public async Task DisposeAsync()
    {
        await _dataSource.DisposeAsync();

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
    public async Task EnsureDefaults_SeedsEverySeriesOnAFreshDatabase()
    {
        var tenant = Guid.CreateVersion7();
        var store = CreateStore(tenant);

        var inserted = await SeedAsync(store, tenant);

        Assert.Equal(DefaultSeriesCount, inserted);
        var codes = await CodesAsync(tenant);
        Assert.Contains("PRJ", codes);
        Assert.Contains("BUD", codes);
        Assert.Contains("IMP", codes);
        Assert.Contains("PTY", codes);
        Assert.Contains("PO", codes);
        Assert.Contains("PAY", codes);
        Assert.Equal(DefaultSeriesCount, codes.Count);
    }

    [Fact]
    public async Task EnsureDefaults_IsIdempotentForTheSameTenant()
    {
        var tenant = Guid.CreateVersion7();
        var store = CreateStore(tenant);

        await SeedAsync(store, tenant);
        var second = await SeedAsync(store, tenant);

        Assert.Equal(0, second);
        Assert.Equal(DefaultSeriesCount, (await CodesAsync(tenant)).Count);
    }

    [Fact]
    public async Task EnsureDefaults_KeepsTenantsApart()
    {
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();

        await SeedAsync(CreateStore(first), first);
        await SeedAsync(CreateStore(second), second);

        Assert.Equal(DefaultSeriesCount, (await CodesAsync(first)).Count);
        Assert.Equal(DefaultSeriesCount, (await CodesAsync(second)).Count);
        Assert.Empty(await DuplicateCodesAsync(first));
    }

    /// <summary>
    /// The exact shape of the merge defect: a duplicated code with a missing comma both invalidates the
    /// statement and, once repaired by hand, would insert two 'PRJ' rows.
    /// </summary>
    [Fact]
    public async Task EnsureDefaults_NeverLeavesADuplicateSeriesCode()
    {
        var tenant = Guid.CreateVersion7();

        await SeedAsync(CreateStore(tenant), tenant);

        Assert.Empty(await DuplicateCodesAsync(tenant));
    }

    private PostgresNumberSeriesStore CreateStore(Guid tenantId)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _adminConnectionString
            })
            .Build();

        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(new TenantId(tenantId));

        return new PostgresNumberSeriesStore(configuration, tenantContext, new UnusedAuditLog());
    }

    private async Task<int> SeedAsync(PostgresNumberSeriesStore store, Guid tenantId)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.Transaction = transaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            setTenant.Parameters.Add(new NpgsqlParameter("tenantId", tenantId.ToString()));
            await setTenant.ExecuteNonQueryAsync();
        }

        var inserted = await store.EnsureDefaultsAsync(connection, transaction);
        await transaction.CommitAsync();
        return inserted;
    }

    private async Task<IReadOnlyList<string>> CodesAsync(Guid tenantId)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT code FROM platform.number_series WHERE tenant_id = @tenant ORDER BY code;";
        command.Parameters.Add(new NpgsqlParameter("tenant", tenantId));

        var codes = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            codes.Add(reader.GetString(0));
        }

        return codes;
    }

    private async Task<IReadOnlyList<string>> DuplicateCodesAsync(Guid tenantId)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT code FROM platform.number_series
            WHERE tenant_id = @tenant
            GROUP BY code
            HAVING count(*) > 1
            ORDER BY code;
            """;
        command.Parameters.Add(new NpgsqlParameter("tenant", tenantId));

        var codes = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            codes.Add(reader.GetString(0));
        }

        return codes;
    }

    /// <summary>The seeding path never writes audit entries; the dependency is required, not used.</summary>
    private sealed class UnusedAuditLog : IAuditLog
    {
        public Task WriteAsync(
            DbConnection connection,
            DbTransaction transaction,
            AuditEntry entry,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("EnsureDefaultsAsync must not write audit entries.");
    }
}
