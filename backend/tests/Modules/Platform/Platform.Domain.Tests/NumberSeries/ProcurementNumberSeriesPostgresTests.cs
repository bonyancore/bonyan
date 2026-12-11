using Construction.Kernel.Tenancy;
using Construction.Platform.Core.Application.NumberSeries;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.NumberSeries;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Platform.Domain.Tests.NumberSeries;

/// <summary>
/// The PO and PAY series are the numbering that PRC-408 (purchase orders) and PRC-411 (payment
/// batches) rely on. The seed must create both, and each must allocate its own prefix on a real
/// PostgreSQL server.
/// </summary>
public sealed class ProcurementNumberSeriesPostgresTests
{
    [LivePostgresFact]
    public async Task Defaults_seed_the_purchase_order_and_payment_batch_series()
    {
        await using var container = new PostgreSqlBuilder("postgres:18")
            .WithDatabase("procurement_number_test")
            .WithUsername("postgres")
            .WithPassword("postgres")
            .Build();
        await container.StartAsync();
        await using var connection = new NpgsqlConnection(container.GetConnectionString());
        await connection.OpenAsync();
        await using (var setup = connection.CreateCommand())
        {
            setup.CommandText = """
                CREATE SCHEMA platform;
                CREATE TABLE platform.number_series (
                    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, code text NOT NULL,
                    name_ar text, name_en text, prefix text NOT NULL, padding int NOT NULL,
                    scope text NOT NULL, format text NOT NULL, start_value bigint NOT NULL,
                    step int NOT NULL DEFAULT 1, is_locked boolean NOT NULL DEFAULT false,
                    UNIQUE (tenant_id, code));
                CREATE TABLE platform.number_series_counters (
                    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, series_id uuid NOT NULL,
                    scope_key text NOT NULL, next_value bigint NOT NULL,
                    UNIQUE (tenant_id, series_id, scope_key));
                CREATE TABLE platform.number_allocations (
                    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, series_id uuid NOT NULL,
                    scope_key text NOT NULL, seq_value bigint NOT NULL, number text NOT NULL,
                    entity_type text, entity_id uuid, allocated_at timestamptz NOT NULL DEFAULT now(),
                    UNIQUE (tenant_id, series_id, number));
                """;
            await setup.ExecuteNonQueryAsync();
        }

        var tenantId = Guid.NewGuid();
        var tenant = new AsyncLocalTenantContext();
        tenant.SetTenant(new TenantId(tenantId));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = container.GetConnectionString()
        }).Build();
        var store = new PostgresNumberSeriesStore(config, tenant, new PostgresAuditLog());

        await using var transaction = await connection.BeginTransactionAsync();
        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.Transaction = transaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenant, true)";
            setTenant.Parameters.AddWithValue("tenant", tenantId.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await store.EnsureDefaultsAsync(connection, transaction);

        await using (var seed = connection.CreateCommand())
        {
            seed.Transaction = transaction;
            seed.CommandText = """
                SELECT code, prefix, padding, scope
                FROM platform.number_series
                WHERE code IN ('PO', 'PAY')
                ORDER BY code
                """;
            await using var reader = await seed.ExecuteReaderAsync();
            var rows = new List<(string Code, string Prefix, int Padding, string Scope)>();
            while (await reader.ReadAsync())
            {
                rows.Add((reader.GetString(0), reader.GetString(1), reader.GetInt32(2), reader.GetString(3)));
            }

            Assert.Equal(2, rows.Count);
            Assert.Equal(("PAY", "PAY", 4, "tenant"), rows[0]);
            Assert.Equal(("PO", "PO", 4, "tenant"), rows[1]);
        }

        var allocator = new PostgresNumberAllocator();
        var order = await allocator.AllocateAsync(connection, transaction,
            new NumberRequest("PO", EntityType: "procurement.purchase_order", EntityId: Guid.NewGuid()));
        var payment = await allocator.AllocateAsync(connection, transaction,
            new NumberRequest("PAY", EntityType: "procurement.payment_batch", EntityId: Guid.NewGuid()));

        Assert.Equal("PO-0001", order.Number);
        Assert.Equal("PAY-0001", payment.Number);

        await using var allocated = connection.CreateCommand();
        allocated.Transaction = transaction;
        allocated.CommandText = """
            SELECT count(*) FROM platform.number_allocations
            WHERE entity_type IN ('procurement.purchase_order', 'procurement.payment_batch')
            """;
        Assert.Equal(2L, (long)(await allocated.ExecuteScalarAsync())!);

        await transaction.RollbackAsync();
    }

    private sealed class LivePostgresFactAttribute : FactAttribute
    {
        public LivePostgresFactAttribute()
        {
            if (!string.Equals(
                    Environment.GetEnvironmentVariable("INTEGRATION_TESTS_ENABLED"),
                    "true",
                    StringComparison.OrdinalIgnoreCase))
            {
                Skip = "Set INTEGRATION_TESTS_ENABLED=true to run PostgreSQL integration tests.";
            }
        }
    }
}
