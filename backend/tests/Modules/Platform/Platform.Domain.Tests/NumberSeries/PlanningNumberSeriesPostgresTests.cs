using Construction.Kernel.Tenancy;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.NumberSeries;
using Construction.Platform.Core.Application.NumberSeries;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Platform.Domain.Tests.NumberSeries;

public sealed class PlanningNumberSeriesPostgresTests
{
    [LivePostgresFact]
    public async Task Defaults_are_valid_sql_idempotent_and_include_all_planning_series()
    {
        await using var container = new PostgreSqlBuilder("postgres:18")
            .WithDatabase("planning_number_test")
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

        Assert.True(await store.EnsureDefaultsAsync(connection, transaction) > 0);
        Assert.Equal(0, await store.EnsureDefaultsAsync(connection, transaction));
        await using var query = connection.CreateCommand();
        query.Transaction = transaction;
        query.CommandText = "SELECT count(*) FROM platform.number_series WHERE code IN ('PLN_PE','PLN_SR','PLN_DR')";
        Assert.Equal(3L, (long)(await query.ExecuteScalarAsync())!);

        var allocator = new PostgresNumberAllocator();
        var number = await allocator.AllocateAsync(connection, transaction,
            new NumberRequest("PLN_SR", EntityType: "planning.site_request", EntityId: Guid.NewGuid()));
        Assert.Equal("SR-0001", number.Number);
        await transaction.RollbackAsync();

        await using var afterRollback = connection.CreateCommand();
        afterRollback.CommandText = "SELECT count(*) FROM platform.number_series";
        Assert.Equal(0L, (long)(await afterRollback.ExecuteScalarAsync())!);
    }

    private sealed class LivePostgresFactAttribute : FactAttribute
    {
        public LivePostgresFactAttribute()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("INTEGRATION_TESTS_ENABLED"), "true", StringComparison.OrdinalIgnoreCase))
                Skip = "Set INTEGRATION_TESTS_ENABLED=true to run PostgreSQL integration tests.";
        }
    }
}
