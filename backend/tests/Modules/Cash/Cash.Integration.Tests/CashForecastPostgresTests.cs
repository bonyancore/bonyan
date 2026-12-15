using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Application;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Persistence;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Xunit;

namespace Construction.Cash.Integration.Tests;

/// <summary>
/// CSH-202 PostgreSQL proof: read-only GET, atomic outbox write, rollback, tenant scoping and
/// concurrent refresh serialization.
/// </summary>
public sealed class CashForecastPostgresTests(CashPostgresFixture fixture)
    : IClassFixture<CashPostgresFixture>
{
    private static readonly FixedClock Clock =
        new FixedClock(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
    private static readonly DateOnly StartWeek = new(2026, 12, 12); // Saturday

    [CashPostgresFact]
    public async Task GetForecast_IsStrictlyReadOnly_AndWritesNoOutboxEvents()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await SeedAsync(tenantId, projectId, receivableAmount: 10_000m, payableAmount: 4_000m);
        var before = await CountOutboxAsync(tenantId);

        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);
            var view = await service.GetForecastAsync(tenantId, projectId, StartWeek);
            Assert.Equal(10_000m, view.Positions[0].ExpectedInflows);
            Assert.Equal(4_000m, view.Positions[0].ExpectedOutflows);
        }

        Assert.Equal(before, await CountOutboxAsync(tenantId));
    }

    [CashPostgresFact]
    public async Task RefreshForecast_WritesRefreshAndShortfallEvents_InCashTransaction()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await SeedAsync(tenantId, projectId, receivableAmount: 1_000m, payableAmount: 5_000m);

        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);
            await service.RefreshForecastAsync(tenantId, projectId, StartWeek, floorAmount: 0m);
        }

        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT type, project_id, tenant_id, payload->>'projectId',
                   payload->>'deficitWeeks', payload->>'shortfallWeekCount'
            FROM platform.outbox
            WHERE tenant_id = @t ORDER BY type;
            """;
        cmd.Parameters.AddWithValue("t", tenantId);
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<(string Type, Guid ProjectId, Guid TenantId, string PayloadProject, string? Deficit, string? ShortfallWeeks)>();
        while (await reader.ReadAsync())
        {
            rows.Add((reader.GetString(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5)));
        }

        Assert.Contains(rows, r => r.Type == "cash.forecast.refreshed.v1" && r.ProjectId == projectId && r.TenantId == tenantId && r.PayloadProject == projectId.ToString() && r.Deficit == "13");
        Assert.Contains(rows, r => r.Type == "cash.shortfall.detected.v1" && r.ProjectId == projectId && r.TenantId == tenantId && r.PayloadProject == projectId.ToString() && r.ShortfallWeeks == "13");
    }

    [CashPostgresFact]
    public async Task RefreshForecast_Rollback_WhenOutboxSaveFails_LeavesNoEvents()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await SeedAsync(tenantId, projectId, receivableAmount: 1_000m, payableAmount: 5_000m);
        var before = await CountOutboxAsync(tenantId);

        await using (var db = CreateDb(tenantId, throwOnOutboxSave: true))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.RefreshForecastAsync(tenantId, projectId, StartWeek));
        }

        Assert.Equal(before, await CountOutboxAsync(tenantId));
    }

    [CashPostgresFact]
    public async Task Concurrent_Refresh_ForSameProject_Serializes_AndWritesBothRuns()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await SeedAsync(tenantId, projectId, receivableAmount: 10_000m, payableAmount: 0m);

        await using var db1 = CreateDb(tenantId);
        await using var db2 = CreateDb(tenantId);
        var s1 = new CashForecastService(db1, TenantContext(tenantId), Clock);
        var s2 = new CashForecastService(db2, TenantContext(tenantId), Clock);

        await Task.WhenAll(
            s1.RefreshForecastAsync(tenantId, projectId, StartWeek),
            s2.RefreshForecastAsync(tenantId, projectId, StartWeek));

        Assert.Equal(2, await CountOutboxByTypeAsync(tenantId, "cash.forecast.refreshed.v1"));
    }

    [CashPostgresFact]
    public async Task RefreshForecast_OutboxRow_IsInvisibleToAnotherTenant_ViaAppRole()
    {
        if (!fixture.Enabled) return;

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await SeedAsync(tenantA, projectId, receivableAmount: 5_000m, payableAmount: 0m);

        await using (var db = CreateDb(tenantA))
        {
            var service = new CashForecastService(db, TenantContext(tenantA), Clock);
            await service.RefreshForecastAsync(tenantA, projectId, StartWeek);
        }

        await using var conn = new NpgsqlConnection(fixture.AppConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var set = conn.CreateCommand())
        {
            set.Transaction = tx;
            set.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
            set.Parameters.AddWithValue("tid", tenantB.ToString());
            await set.ExecuteNonQueryAsync();
        }

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT COUNT(*) FROM platform.outbox WHERE project_id = @p;";
        cmd.Parameters.AddWithValue("p", projectId);
        var count = (long)(await cmd.ExecuteScalarAsync())!;
        await tx.CommitAsync();
        Assert.Equal(0, count);
    }

    private CashDbContext CreateDb(Guid tenantId, bool throwOnOutboxSave = false)
    {
        var builder = new DbContextOptionsBuilder<CashDbContext>()
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CashDbContext.Schema))
            .UseSnakeCaseNamingConvention();
        if (throwOnOutboxSave)
            builder.AddInterceptors(new ThrowOnOutboxSaveInterceptor());
        return new CashDbContext(builder.Options, TenantContext(tenantId));
    }

    private static SettableTenantContext TenantContext(Guid tenantId)
    {
        var ctx = new SettableTenantContext();
        ctx.SetTenant(new Construction.Kernel.Tenancy.TenantId(tenantId));
        return ctx;
    }

    private async Task SeedAsync(Guid tenantId, Guid projectId, decimal receivableAmount, decimal payableAmount)
    {
        await using var db = CreateDb(tenantId);
        if (receivableAmount > 0)
        {
            db.Receivables.Add(Receivable.Create(
                tenantId, projectId, "payment_cert", Guid.NewGuid(), 1, StartWeek.AddDays(2),
                receivableAmount, "SAR", 100, Guid.NewGuid(), Clock));
        }

        if (payableAmount > 0)
        {
            db.Payables.Add(Payable.Create(
                tenantId, projectId, "supplier_invoice", Guid.NewGuid(), 1, StartWeek.AddDays(3),
                payableAmount, "SAR", Guid.NewGuid(), Clock));
        }

        await db.SaveChangesAsync();
    }

    private async Task<long> CountOutboxAsync(Guid tenantId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM platform.outbox WHERE tenant_id = @t;";
        cmd.Parameters.AddWithValue("t", tenantId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<long> CountOutboxByTypeAsync(Guid tenantId, string type)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM platform.outbox WHERE tenant_id = @t AND type = @type;";
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("type", type);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }

    private sealed class ThrowOnOutboxSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<OutboxMessage>()
                .Any(e => e.State == EntityState.Added) == true)
            {
                throw new InvalidOperationException("Simulated outbox save failure.");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
