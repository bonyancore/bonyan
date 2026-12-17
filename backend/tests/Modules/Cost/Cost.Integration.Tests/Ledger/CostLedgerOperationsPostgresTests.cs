using Construction.Core.Infrastructure;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Core.Application.Ledger;
using Construction.Cost.Core.Application.Periods;
using Construction.Cost.Infrastructure;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Cost.Integration.Tests.Ledger;

/// <summary>
/// CST-202 &amp; CST-205 PostgreSQL proof: PostingSuspense replay + period close guard,
/// ManualAccrual, and BR-CST-15 single-transaction Reversal + Reclassification.
/// </summary>
public sealed class CostLedgerOperationsPostgresTests(CostPostgresFixture fixture)
    : IClassFixture<CostPostgresFixture>
{
    private static readonly Guid ActorId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid CloserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [DockerFact]
    public async Task ManualAccrual_CreatesAccruedEntry_AndRequiresReason()
    {
        await using var scope = await OpenAsync();

        var invalid = await scope.Ops.CreateManualAccrualAsync(new ManualAccrualRequest(
            scope.ProjectId, scope.WorkPackageId, scope.CostCodeId, 250m, "SAR", 1m,
            new DateOnly(2026, 12, 10), "   "));
        Assert.False(invalid.IsSuccess);

        var ok = await scope.Ops.CreateManualAccrualAsync(new ManualAccrualRequest(
            scope.ProjectId, scope.WorkPackageId, scope.CostCodeId, 250m, "SAR", 1m,
            new DateOnly(2026, 12, 10), "Month-end utility accrual"));
        Assert.True(ok.IsSuccess);
        Assert.Single(ok.Value.EntryIds);

        var total = await scope.Reader.SumMeasureAsync(scope.ProjectId, null, CostMeasure.Accrued);
        Assert.Equal(250m, total);
    }

    [DockerFact]
    public async Task ReclassifyEntry_ReversesAndRepostsInOneTransaction_PreservingTotals()
    {
        await using var scope = await OpenAsync();

        var post = await scope.Ops.CreateManualAccrualAsync(new ManualAccrualRequest(
            scope.ProjectId, null, null, 400m, "SAR", 1m,
            new DateOnly(2026, 12, 10), "Unallocated accrual"));
        Assert.True(post.IsSuccess);
        var entryId = post.Value.EntryIds[0];

        var unallocatedBefore = await scope.Reader.UnallocatedAsync(scope.ProjectId, null);
        Assert.NotEmpty(unallocatedBefore.Rows);

        var reclass = await scope.Ops.ReclassifyEntryAsync(entryId, new ReclassifyEntryRequest(
            scope.WorkPackageId, scope.CostCodeId, "Allocate to WP-1 / CC-1"));
        Assert.True(reclass.IsSuccess);
        Assert.Single(reclass.Value.ReclassifiedEntryIds);

        // Net accrued total remains 400m, and unallocated balance drops to 0.
        var total = await scope.Reader.SumMeasureAsync(scope.ProjectId, null, CostMeasure.Accrued);
        Assert.Equal(400m, total);

        // The original entry and its reversal both stay on the unallocated list (append-only), but
        // they net to zero, so nothing is left unallocated for this measure.
        var unallocatedAfter = await scope.Reader.UnallocatedAsync(scope.ProjectId, null);
        Assert.Equal(0m, unallocatedAfter.Rows.Sum(row => row.AmountBase));
    }

    [DockerFact]
    public async Task PostingSuspense_BlocksPeriodClose_AndRollForwardReplayUnblocksClose()
    {
        await using var scope = await OpenAsync();

        // Set tenant late-posting policy to 'suspend' (BR-CST-26).
        await SetLatePostingPolicyAsync(scope.Tenant, "suspend");

        // Create and close Nov 2026, and create open Dec 2026.
        var nov = await scope.Periods.GetOrCreateAsync(scope.ProjectId, 2026, 11, ActorId);
        Assert.True(nov.IsSuccess);
        Assert.True((await scope.Periods.PrepareAsync(nov.Value.Id, ActorId, null)).IsSuccess);
        Assert.True((await scope.Periods.CloseAsync(nov.Value.Id, CloserId, null)).IsSuccess);

        var dec = await scope.Periods.GetOrCreateAsync(scope.ProjectId, 2026, 12, ActorId);
        Assert.True(dec.IsSuccess);

        // Attempt to post into closed Nov 2026 -> parked in posting_suspense.
        await using (var tx = await scope.Db.Database.BeginTransactionAsync())
        {
            var res = await scope.Writer.PostAsync(
            [
                new LedgerEntryDraft(
                    scope.ProjectId, scope.WorkPackageId, scope.CostCodeId, null,
                    CostMeasure.Accrued, EntryKind.Accrual, 300m, "SAR", 1m, 0m,
                    new DateOnly(2026, 11, 15), "goods_receipt", Guid.CreateVersion7(), null, 1,
                    "goods_receipt:suspense-test-1:accrual")
            ]);
            Assert.True(res.IsSuspended);
            Assert.Single(res.SuspenseIds);
            await tx.CommitAsync();
        }

        // Reopen Nov 2026, verify close is blocked while parked suspense exists.
        var reopened = await scope.Periods.ReopenAsync(nov.Value.Id, CloserId, "Review suspense", null);
        Assert.True(reopened.IsSuccess);

        var blockedClose = await scope.Periods.CloseAsync(nov.Value.Id, CloserId, null);
        Assert.False(blockedClose.IsSuccess);
        Assert.Equal("cost.period_has_parked_suspense", blockedClose.Error.Code);

        // List suspense and replay with roll_forward into open Dec 2026.
        var list = await scope.Ops.ListSuspenseAsync(scope.ProjectId, nov.Value.Id);
        Assert.True(list.IsSuccess);
        Assert.Single(list.Value);

        var replay = await scope.Ops.ReplaySuspenseAsync(
            list.Value[0].Id,
            new ReplaySuspenseRequest("roll_forward", dec.Value.Id));
        Assert.True(replay.IsSuccess);
        Assert.Single(replay.Value.EntryIds);

        // Suspense list is now empty, Nov 2026 closes cleanly, and Dec 2026 holds the 300m accrued total.
        var listAfter = await scope.Ops.ListSuspenseAsync(scope.ProjectId, nov.Value.Id);
        Assert.True(listAfter.IsSuccess);
        Assert.Empty(listAfter.Value);

        Assert.True((await scope.Periods.CloseAsync(nov.Value.Id, CloserId, null)).IsSuccess);
        Assert.Equal(300m, await scope.Reader.SumMeasureAsync(scope.ProjectId, dec.Value.Id, CostMeasure.Accrued));
    }

    private async Task SetLatePostingPolicyAsync(TenantId tenant, string policy)
    {
        // cost_settings is under forced RLS, so the writing session must carry the tenant GUC.
        await using var conn = new NpgsqlConnection(fixture.AppBuilder().ConnectionString);
        await conn.OpenAsync();

        await using (var setTenant = conn.CreateCommand())
        {
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
            setTenant.Parameters.AddWithValue("tenantId", tenant.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO cost.cost_settings
                (id, tenant_id, late_posting_policy, created_at, updated_at)
            VALUES (@id, @tenantId, @p, now(), now())
            ON CONFLICT (tenant_id) DO UPDATE SET late_posting_policy = @p;
            """;
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("tenantId", tenant.Value);
        cmd.Parameters.AddWithValue("p", policy);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<OpsScope> OpenAsync()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppBuilder().ConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<IUserContext, AnonymousUserContext>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddLogging();
        services.AddCoreInfrastructure(configuration);
        services.AddPlatformInfrastructure(configuration);
        services.AddCostInfrastructure(configuration);

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateAsyncScope();
        var resolved = TenantId.New();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(resolved);

        var refs = await fixture.SeedCoreReferencesAsync(resolved);

        return new OpsScope(
            provider,
            scope,
            resolved,
            refs.ProjectId,
            refs.WorkPackageId,
            refs.CostCodeId,
            scope.ServiceProvider.GetRequiredService<CostDbContext>(),
            scope.ServiceProvider.GetRequiredService<ILedgerWriter>(),
            scope.ServiceProvider.GetRequiredService<ILedgerReader>(),
            scope.ServiceProvider.GetRequiredService<ICostPeriodService>(),
            scope.ServiceProvider.GetRequiredService<ICostLedgerOperationsService>());
    }

    private sealed class AnonymousUserContext : IUserContext
    {
        public Guid? UserId => null;
        public bool IsAuthenticated => false;
    }

    private sealed class OpsScope(
        ServiceProvider provider,
        AsyncServiceScope scope,
        TenantId tenant,
        Guid projectId,
        Guid workPackageId,
        Guid costCodeId,
        CostDbContext db,
        ILedgerWriter writer,
        ILedgerReader reader,
        ICostPeriodService periods,
        ICostLedgerOperationsService ops) : IAsyncDisposable
    {
        public TenantId Tenant { get; } = tenant;
        public Guid ProjectId { get; } = projectId;
        public Guid WorkPackageId { get; } = workPackageId;
        public Guid CostCodeId { get; } = costCodeId;
        public CostDbContext Db { get; } = db;
        public ILedgerWriter Writer { get; } = writer;
        public ILedgerReader Reader { get; } = reader;
        public ICostPeriodService Periods { get; } = periods;
        public ICostLedgerOperationsService Ops { get; } = ops;

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
