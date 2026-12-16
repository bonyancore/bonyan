using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Application;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Cash.Infrastructure.Persistence.Repositories;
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

        await using var check = CreateDb(tenantId);
        var snapshot = await check.ForecastSnapshots
            .SingleAsync(s => s.TenantId == tenantId && s.ProjectId == projectId);
        Assert.Equal(2, snapshot.InputVersion);
        Assert.Equal(1, snapshot.RowVersion);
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

    [CashPostgresFact]
    public async Task GetForecast_WithoutSettings_StartsAtZeroAndReportsWarning()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await SeedAsync(tenantId, projectId, receivableAmount: 1_000m, payableAmount: 0m);

        await using var db = CreateDb(tenantId);
        var service = new CashForecastService(db, TenantContext(tenantId), Clock);
        var view = await service.GetForecastAsync(tenantId, projectId, StartWeek);

        Assert.Equal(0m, view.OpeningBalance);
        Assert.Equal("missing", view.OpeningBalanceSource);
        Assert.Contains("cash.opening_balance_missing", view.Warnings);
        Assert.Equal(0m, view.Positions[0].OpeningBalance);
    }

    [CashPostgresFact]
    public async Task GetForecast_WithSettings_UsesOpeningBalanceInWeekOne()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await SeedAsync(tenantId, projectId, receivableAmount: 1_000m, payableAmount: 4_000m);
        await using (var db = CreateDb(tenantId))
        {
            var repo = new ForecastSettingsRepository(db);
            await repo.UpsertAsync(
                tenantId, projectId, 2_500m, "SAR", new DateOnly(2026, 12, 1), Guid.NewGuid(), Clock);
        }

        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);
            var view = await service.GetForecastAsync(tenantId, projectId, StartWeek);

            Assert.Equal(2_500m, view.OpeningBalance);
            Assert.Equal("settings", view.OpeningBalanceSource);
            Assert.Empty(view.Warnings);
            // 2,500 opening + 1,000 inflow - 4,000 outflow = -500 closing in week 1.
            Assert.Equal(2_500m, view.Positions[0].OpeningBalance);
            Assert.Equal(-500m, view.Positions[0].ClosingBalance);
            Assert.True(view.Positions[0].IsShortfall);
            Assert.Equal(13, view.DeficitWeeks);
        }
    }

    [CashPostgresFact]
    public async Task GetForecast_ConservativeScenario_DefersMediumAndLowConfidenceInflowsBy14Days()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var anchor = StartWeek.AddDays(2); // Monday of week 1

        await using (var db = CreateDb(tenantId))
        {
            db.ForecastSettings.Add(ForecastSetting.Create(tenantId, projectId, 1_000m, "SAR", new DateOnly(2026, 12, 1), Guid.NewGuid(), Clock));
            // High confidence (>=80%): stays in week 1, contributes 800.
            db.Receivables.Add(Receivable.Create(tenantId, projectId, "payment_cert", Guid.NewGuid(), 1,
                anchor, 1_000m, "SAR", 80, Guid.NewGuid(), Clock));
            // Medium confidence (50-79%): slips 14 days to week 3, contributes 700.
            db.Receivables.Add(Receivable.Create(tenantId, projectId, "payment_cert", Guid.NewGuid(), 1,
                anchor, 1_000m, "SAR", 70, Guid.NewGuid(), Clock));
            // Low confidence (<50%): slips 14 days to week 3, contributes 300.
            db.Receivables.Add(Receivable.Create(tenantId, projectId, "payment_cert", Guid.NewGuid(), 1,
                anchor, 1_000m, "SAR", 30, Guid.NewGuid(), Clock));
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);
            var view = await service.GetForecastAsync(tenantId, projectId, StartWeek, weeks: 4, floorAmount: 1_500m);

            // Normal: week 1 = 1,000 + 800 + 700 + 300 = 2,800 (no shortfall).
            Assert.Equal(1_800m, view.Positions[0].ExpectedInflows);
            Assert.Equal(2_800m, view.Positions[0].ClosingBalance);
            Assert.False(view.Positions[0].IsShortfall);

            // Conservative: week 1 = 1,000 + 800 = 1,800 (closing 1,800 >= floor 1,500); week 2 = 1,800; week 3 = 1,800 + 1,000 = 2,800.
            Assert.Equal(1_800m, view.Positions[0].ConservativeClosingBalance);
            Assert.False(view.Positions[0].IsConservativeShortfall);
            Assert.Equal(1_800m, view.Positions[1].ConservativeClosingBalance);
            Assert.Equal(2_800m, view.Positions[2].ConservativeClosingBalance);
            Assert.Equal(1_800m, view.ConservativeMinBalance);
            Assert.Null(view.ConservativeFirstShortfallWeek);
            Assert.Null(view.ConservativeDeficitAmount);
        }
    }

    [CashPostgresFact]
    public async Task GetForecast_ConservativeScenario_ReportsFirstShortfallWeekAndDeficitAmount()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var anchor = StartWeek.AddDays(2);

        await using (var db = CreateDb(tenantId))
        {
            db.ForecastSettings.Add(ForecastSetting.Create(tenantId, projectId, 1_000m, "SAR", new DateOnly(2026, 12, 1), Guid.NewGuid(), Clock));
            // Medium confidence inflow in week 1 slips to week 3 under the conservative scenario.
            db.Receivables.Add(Receivable.Create(tenantId, projectId, "payment_cert", Guid.NewGuid(), 1,
                anchor, 5_000m, "SAR", 70, Guid.NewGuid(), Clock));
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);
            var view = await service.GetForecastAsync(tenantId, projectId, StartWeek, weeks: 4, floorAmount: 2_000m);

            // Normal week 1 closes at 1,000 + 3,500 = 4,500 -> no shortfall.
            Assert.Equal(4_500m, view.Positions[0].ClosingBalance);
            Assert.Equal(0, view.DeficitWeeks);

            // Conservative week 1 and 2 close at 1,000 -> below floor 2,000 by 1,000.
            Assert.Equal(1_000m, view.Positions[0].ConservativeClosingBalance);
            Assert.True(view.Positions[0].IsConservativeShortfall);
            Assert.Equal(StartWeek, view.ConservativeFirstShortfallWeek);
            Assert.Equal(1_000m, view.ConservativeMinBalance);
            Assert.Equal(1_000m, view.ConservativeDeficitAmount);
            Assert.Equal(4_500m, view.Positions[2].ConservativeClosingBalance);
        }
    }

    [CashPostgresFact]
    public async Task DirtyRefresh_WaitsForDebounce_RefreshesOnce_AndClearsDirtyMarker()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await SeedAsync(tenantId, projectId, receivableAmount: 5_000m, payableAmount: 0m);

        await using (var db = CreateDb(tenantId))
        {
            var tracker = new ForecastDirtyTracker(db);
            await tracker.MarkDirtyAsync(tenantId, projectId, "receivable.created", Clock.UtcNow);
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);

            // 60-second debounce not elapsed yet: skip without writing events or clearing the marker.
            Assert.False(await service.RefreshDirtyForecastAsync(
                tenantId, projectId, StartWeek, 13, 0m,
                dueBefore: Clock.UtcNow.AddSeconds(-60), expectedDirtyVersion: 1));
        }

        Assert.Equal(0, await CountOutboxAsync(tenantId));
        Assert.Equal(1, await CountDirtyAsync(tenantId));

        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);

            Assert.True(await service.RefreshDirtyForecastAsync(
                tenantId, projectId, StartWeek, 13, 0m,
                dueBefore: Clock.UtcNow, expectedDirtyVersion: 1));

            // Repeating with the already-consumed marker is a no-op (idempotent, no duplicate events).
            Assert.False(await service.RefreshDirtyForecastAsync(
                tenantId, projectId, StartWeek, 13, 0m,
                dueBefore: Clock.UtcNow, expectedDirtyVersion: 1));
        }

        Assert.Equal(1, await CountOutboxByTypeAsync(tenantId, "cash.forecast.refreshed.v1"));
        Assert.Equal(0, await CountDirtyAsync(tenantId));
    }

    [CashPostgresFact]
    public async Task DirtyTracker_MultipleChangesResetDebounceAndIncrementVersion()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var later = Clock.UtcNow.AddSeconds(30);

        await using (var db = CreateDb(tenantId))
        {
            var tracker = new ForecastDirtyTracker(db);
            await tracker.MarkDirtyAsync(tenantId, projectId, "receivable.created", Clock.UtcNow);
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDb(tenantId))
        {
            var tracker = new ForecastDirtyTracker(db);
            await tracker.MarkDirtyAsync(tenantId, projectId, "payable.paid", later);
            await db.SaveChangesAsync();
        }

        await using var check = CreateDb(tenantId);
        var state = Assert.Single(await check.ForecastDirtyStates
            .Where(d => d.TenantId == tenantId && d.ProjectId == projectId).ToListAsync());
        Assert.Equal(2, state.Version);
        Assert.Equal("payable.paid", state.Reason);
        Assert.Equal(later, state.DirtySince);
        var dueRepository = new ForecastDirtyRepository(check);
        Assert.Single(await dueRepository.GetDueAsync(tenantId, dueBefore: later, null, null, 10));
        Assert.Empty(await dueRepository.GetDueAsync(
            tenantId, dueBefore: later.AddSeconds(-1), null, null, 10));
    }

    [CashPostgresFact]
    public async Task ForecastSettings_Upsert_UpdatesExistingRowAndEnforcesTenantIsolation()
    {
        if (!fixture.Enabled) return;

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var actor = Guid.NewGuid();

        await using (var db = CreateDb(tenantA))
        {
            var repo = new ForecastSettingsRepository(db);
            var created = await repo.UpsertAsync(
                tenantA, projectId, 10_000m, "sar", new DateOnly(2026, 12, 1), actor, Clock);
            Assert.Equal(10_000m, created.OpeningBalanceAmount);
            Assert.Equal("SAR", created.Currency);
            Assert.Equal(new DateOnly(2026, 12, 1), created.OpeningBalanceDate);
            Assert.Equal(0, created.RowVersion);

            var updated = await repo.UpsertAsync(
                tenantA, projectId, 12_500m, "USD", new DateOnly(2026, 12, 10), actor, Clock);
            Assert.Equal(12_500m, updated.OpeningBalanceAmount);
            Assert.Equal("USD", updated.Currency);
            Assert.Equal(new DateOnly(2026, 12, 10), updated.OpeningBalanceDate);
            Assert.Equal(1, updated.RowVersion);

            await Assert.ThrowsAsync<Construction.Kernel.DomainRuleViolation>(() =>
                repo.UpsertAsync(tenantA, projectId, 100m, "US", new DateOnly(2026, 12, 10), actor, Clock));
            await Assert.ThrowsAsync<Construction.Kernel.DomainRuleViolation>(() =>
                repo.UpsertAsync(tenantA, projectId, 100m, "SAR", new DateOnly(2026, 12, 16), actor, Clock));
        }

        await using (var db = CreateDb(tenantB))
        {
            var repo = new ForecastSettingsRepository(db);
            Assert.Null(await repo.GetAsync(tenantB, projectId));
        }
    }

    [CashPostgresFact]
    public async Task GetForecast_13WeekBoundaries_AndInflowSourcesAndDeficitReasons()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var firstSource = Guid.NewGuid();
        var lastSource = Guid.NewGuid();
        var outsideSource = Guid.NewGuid();
        await using (var db = CreateDb(tenantId))
        {
            db.Receivables.Add(Receivable.Create(tenantId, projectId, "payment_cert",
                firstSource, 1, StartWeek, 1_000m, "SAR", 100, actor, Clock));
            db.Receivables.Add(Receivable.Create(tenantId, projectId, "payment_cert",
                lastSource, 1, StartWeek.AddDays(13 * 7 - 1), 2_000m, "SAR", 80, actor, Clock));
            db.Receivables.Add(Receivable.Create(tenantId, projectId, "payment_cert",
                outsideSource, 1, StartWeek.AddDays(13 * 7), 9_000m, "SAR", 100, actor, Clock));
            db.Payables.Add(Payable.Create(tenantId, projectId, "supplier_invoice",
                Guid.NewGuid(), 1, StartWeek.AddDays(1), 5_000m, "SAR", actor, Clock));
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);
            var view = await service.GetForecastAsync(tenantId, projectId, StartWeek, 13);
            Assert.Equal(13, view.Weeks);
            Assert.Equal(13, view.Positions.Count);
            Assert.Equal(StartWeek, view.Positions[0].WeekStarting);
            Assert.Equal(StartWeek.AddDays(12 * 7), view.Positions[12].WeekStarting);
            Assert.Equal(StartWeek.AddDays(13 * 7 - 1), view.Positions[12].WeekStarting.AddDays(6));

            // Week 1 includes first source and is shortfall due to outflow > inflow.
            Assert.Equal(1_000m, view.Positions[0].ExpectedInflows);
            var firstInflow = Assert.Single(view.Positions[0].InflowSources);
            Assert.Equal(firstSource, firstInflow.SourceId);
            Assert.Equal(1_000m, firstInflow.ExpectedInflow);
            Assert.True(view.Positions[0].IsShortfall);
            Assert.Contains("outflows_exceed_available_cash", view.Positions[0].DeficitReasons);

            // Week 13 includes last source on the last day; outside-start boundary is excluded.
            Assert.Equal(1_600m, view.Positions[12].ExpectedInflows);
            var lastInflow = Assert.Single(view.Positions[12].InflowSources);
            Assert.Equal(lastSource, lastInflow.SourceId);
            Assert.DoesNotContain(view.Positions.SelectMany(p => p.InflowSources),
                s => s.SourceId == outsideSource);
        }
    }

    [CashPostgresFact]
    public async Task StaleDirtyRefresh_WithOldVersion_DoesNotOverwriteNewerDirtyMarker()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await SeedAsync(tenantId, projectId, receivableAmount: 5_000m, payableAmount: 0m);

        await using (var db = CreateDb(tenantId))
        {
            var tracker = new ForecastDirtyTracker(db);
            await tracker.MarkDirtyAsync(tenantId, projectId, "receivable.created", Clock.UtcNow);
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);
            Assert.True(await service.RefreshDirtyForecastAsync(
                tenantId, projectId, StartWeek, 13, 0m, Clock.UtcNow, expectedDirtyVersion: 1));
        }

        await using (var db = CreateDb(tenantId))
        {
            var tracker = new ForecastDirtyTracker(db);
            await tracker.MarkDirtyAsync(tenantId, projectId, "payable.created", Clock.UtcNow);
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);
            // Old worker attempt holds version 1, but the marker is version 2.
            Assert.False(await service.RefreshDirtyForecastAsync(
                tenantId, projectId, StartWeek, 13, 0m, Clock.UtcNow, expectedDirtyVersion: 1));
            // Consume(1->2), then Mark(2->3); version never resets to 1 across refresh cycles.
            Assert.True(await service.RefreshDirtyForecastAsync(
                tenantId, projectId, StartWeek, 13, 0m, Clock.UtcNow, expectedDirtyVersion: 3));
        }

        Assert.Equal(2, await CountOutboxByTypeAsync(tenantId, "cash.forecast.refreshed.v1"));
        Assert.Equal(0, await CountDirtyAsync(tenantId));
    }

    [CashPostgresFact]
    public async Task RefreshForecast_PersistsSnapshotMetadata_AndKeepsPreviousOnFailure()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await SeedAsync(tenantId, projectId, receivableAmount: 1_000m, payableAmount: 0m);

        Construction.Cash.Contracts.Dtos.CashForecastView first;
        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);
            first = await service.RefreshForecastAsync(tenantId, projectId, StartWeek);
        }

        Assert.Equal(Clock.UtcNow, first.LastRefreshedAt);
        Assert.Equal(1, first.InputVersion);
        Assert.NotNull(first.InputFingerprint);
        Assert.Matches("^[0-9a-f]{64}$", first.InputFingerprint!);
        Assert.Null(first.ConsumedDirtyVersion);
        var firstFingerprint = first.InputFingerprint!;

        await using (var db = CreateDb(tenantId))
        {
            var stored = await db.ForecastSnapshots
                .SingleAsync(s => s.TenantId == tenantId && s.ProjectId == projectId);
            Assert.Equal(1, stored.InputVersion);
            Assert.Equal(firstFingerprint, stored.InputFingerprint);
            Assert.Equal(Clock.UtcNow, stored.LastRefreshedAt);
            Assert.Equal(0, stored.RowVersion);

            var service = new CashForecastService(db, TenantContext(tenantId), Clock);
            var view = await service.GetForecastAsync(tenantId, projectId, StartWeek);
            Assert.Equal(1, view.InputVersion);
            Assert.Equal(firstFingerprint, view.InputFingerprint);
            Assert.Equal(Clock.UtcNow, view.LastRefreshedAt);
        }

        var beforeFailureOutbox = await CountOutboxByTypeAsync(tenantId, "cash.forecast.refreshed.v1");
        await using (var db = CreateDb(tenantId))
        {
            db.Receivables.Add(Receivable.Create(
                tenantId, projectId, "payment_cert", Guid.NewGuid(), 1, StartWeek.AddDays(3),
                500m, "SAR", 100, Guid.NewGuid(), Clock));
            await db.SaveChangesAsync();
        }

        var later = new FixedClock(Clock.UtcNow.AddMinutes(5));
        await using (var db = CreateDb(tenantId, throwOnOutboxSave: true))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), later);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.RefreshForecastAsync(tenantId, projectId, StartWeek));
        }

        await using (var db = CreateDb(tenantId))
        {
            var stored = await db.ForecastSnapshots
                .SingleAsync(s => s.TenantId == tenantId && s.ProjectId == projectId);
            Assert.Equal(1, stored.InputVersion);
            Assert.Equal(firstFingerprint, stored.InputFingerprint);
            Assert.Equal(Clock.UtcNow, stored.LastRefreshedAt);
            Assert.Equal(0, stored.RowVersion);
        }
        Assert.Equal(beforeFailureOutbox, await CountOutboxByTypeAsync(tenantId, "cash.forecast.refreshed.v1"));

        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), later);
            var second = await service.RefreshForecastAsync(tenantId, projectId, StartWeek);
            Assert.Equal(2, second.InputVersion);
            Assert.Equal(later.UtcNow, second.LastRefreshedAt);
            Assert.NotEqual(firstFingerprint, second.InputFingerprint);
            Assert.Matches("^[0-9a-f]{64}$", second.InputFingerprint!);
        }
        Assert.Equal(beforeFailureOutbox + 1, await CountOutboxByTypeAsync(tenantId, "cash.forecast.refreshed.v1"));
    }

    [CashPostgresFact]
    public async Task DirtyRefresh_RecordsConsumedDirtyVersion_SeparatelyFromInputVersion()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await SeedAsync(tenantId, projectId, receivableAmount: 5_000m, payableAmount: 0m);

        await using (var db = CreateDb(tenantId))
        {
            await new ForecastDirtyTracker(db).MarkDirtyAsync(
                tenantId, projectId, "receivable.created", Clock.UtcNow.AddMinutes(-2));
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);
            Assert.True(await service.RefreshDirtyForecastAsync(
                tenantId, projectId, StartWeek, 13, 0m, Clock.UtcNow, expectedDirtyVersion: 1));
        }

        string firstFingerprint;
        await using (var db = CreateDb(tenantId))
        {
            var stored = await db.ForecastSnapshots
                .SingleAsync(s => s.TenantId == tenantId && s.ProjectId == projectId);
            Assert.Equal(1, stored.InputVersion);
            Assert.Equal(1, stored.ConsumedDirtyVersion);
            Assert.Equal(Clock.UtcNow, stored.LastRefreshedAt);
            firstFingerprint = stored.InputFingerprint;
            Assert.Matches("^[0-9a-f]{64}$", firstFingerprint);
        }

        await using (var db = CreateDb(tenantId))
        {
            await new ForecastDirtyTracker(db).MarkDirtyAsync(
                tenantId, projectId, "payable.created", Clock.UtcNow);
            await db.SaveChangesAsync();
        }

        var later = new FixedClock(Clock.UtcNow.AddMinutes(1));
        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), later);
            // Consume 1->2 then Mark 2->3: the Dirty version stays separate from InputVersion.
            Assert.True(await service.RefreshDirtyForecastAsync(
                tenantId, projectId, StartWeek, 13, 0m, later.UtcNow, expectedDirtyVersion: 3));
        }

        await using (var db = CreateDb(tenantId))
        {
            var stored = await db.ForecastSnapshots
                .SingleAsync(s => s.TenantId == tenantId && s.ProjectId == projectId);
            Assert.Equal(2, stored.InputVersion);
            Assert.Equal(3, stored.ConsumedDirtyVersion);
            Assert.Equal(firstFingerprint, stored.InputFingerprint);
            Assert.Equal(later.UtcNow, stored.LastRefreshedAt);
            Assert.Equal(1, stored.RowVersion);

            var service = new CashForecastService(db, TenantContext(tenantId), later);
            var view = await service.GetForecastAsync(tenantId, projectId, StartWeek);
            Assert.Equal(2, view.InputVersion);
            Assert.Equal(3, view.ConsumedDirtyVersion);
            Assert.Equal(firstFingerprint, view.InputFingerprint);
        }
    }

    [CashPostgresFact]
    public async Task ConservativeScenario_DefersEachInflowExactlyOnce_AndKeeps13WeekBoundary()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var mediumSourceId = Guid.NewGuid();
        var boundarySourceId = Guid.NewGuid();
        await using (var db = CreateDb(tenantId))
        {
            // Medium + low confidence in week 1 defer to week 3 once each.
            db.Receivables.Add(Receivable.Create(tenantId, projectId, "payment_cert",
                mediumSourceId, 1, StartWeek, 1_000m, "SAR", 70, actor, Clock));
            db.Receivables.Add(Receivable.Create(tenantId, projectId, "payment_cert",
                Guid.NewGuid(), 1, StartWeek, 1_000m, "SAR", 30, actor, Clock));
            // Medium confidence in the last day of week 13 shifts past the 13-week window.
            db.Receivables.Add(Receivable.Create(tenantId, projectId, "payment_cert",
                boundarySourceId, 1, StartWeek.AddDays(13 * 7 - 1), 1_000m, "SAR", 50, actor, Clock));
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDb(tenantId))
        {
            var service = new CashForecastService(db, TenantContext(tenantId), Clock);
            var view = await service.GetForecastAsync(tenantId, projectId, StartWeek, 13);

            // Normal view: week 1 has both early sources; week 13 has the boundary source once.
            Assert.Equal(1_000m, view.Positions[0].ExpectedInflows);
            Assert.Equal(500m, view.Positions[12].ExpectedInflows);
            Assert.Equal(1_500m, view.Positions.Sum(p => p.ExpectedInflows));
            Assert.Equal(1, view.Positions.SelectMany(p => p.InflowSources)
                .Count(s => s.SourceId == boundarySourceId));

            // Conservative view: week 1 and week 2 have 0; week 3 gets the 1,000 once.
            Assert.Equal(0m, view.Positions[0].ConservativeClosingBalance);
            Assert.Equal(0m, view.Positions[1].ConservativeClosingBalance);
            Assert.Equal(1_000m, view.Positions[2].ConservativeClosingBalance);
            for (var week = 3; week < 13; week++)
            {
                Assert.Equal(view.Positions[2].ConservativeClosingBalance,
                    view.Positions[week].ConservativeClosingBalance);
            }

            // Week 13 boundary source is excluded from conservative totals (deferred past window).
            Assert.Equal(1_000m, view.Positions[12].ConservativeClosingBalance);
            var conservativeIncrease = view.Positions
                .Select((p, i) => p.ConservativeClosingBalance
                    - (i == 0 ? 0m : view.Positions[i - 1].ConservativeClosingBalance))
                .Sum();
            Assert.Equal(1_000m, conservativeIncrease);
        }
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

    private async Task<long> CountDirtyAsync(Guid tenantId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM cash.forecast_dirty_state WHERE tenant_id = @t AND dirty_since < '9999-01-01T00:00:00Z'::timestamptz;";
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
