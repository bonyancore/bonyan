using System.Text.Json;
using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Contracts.Periods;
using Construction.Cost.Core.Application.Periods;
using Construction.Cost.Infrastructure;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Core.Infrastructure;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Cost.Integration.Tests.Ledger;

/// <summary>
/// CST-202 on real PostgreSQL: the ledger writes, its idempotency, the append-only protection (both the
/// grant and the trigger), the reversal, the period guard under the two late-posting policies, the
/// per-measure totals and the close snapshot. Nothing here is in-memory: every assertion reads the
/// database that the production migration created.
/// </summary>
public sealed class LedgerPostgresTests(CostPostgresFixture fixture) : IClassFixture<CostPostgresFixture>
{
    private static readonly Guid Preparer = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid Closer = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private const string Project = "SAR";

    // ---------- Migration, RLS and the append-only protection ----------

    [DockerFact]
    public async Task I01_ForcedRls_HidesAnotherTenantsEntries()
    {
        await using var scope = await OpenAsync();
        await PostAsync(scope, Accrual(scope.ProjectId, 100m, "rls-1"));

        var visible = await CountAsTenantAsync(scope.Tenant, "cost.cost_entries");

        Assert.Equal(1L, visible);

        var otherTenant = TenantId.New();
        Assert.Equal(0L, await CountAsTenantAsync(otherTenant, "cost.cost_entries"));
    }

    [DockerFact]
    public async Task I02_UpdateDeleteAndTruncateAreRejectedForTheAppRole()
    {
        await using var scope = await OpenAsync();
        await PostAsync(scope, Accrual(scope.ProjectId, 100m, "append-1"));

        var update = await TryRawAsync(scope.Tenant, "UPDATE cost.cost_entries SET amount = 1;");
        var delete = await TryRawAsync(scope.Tenant, "DELETE FROM cost.cost_entries;");
        var truncate = await TryRawAsync(scope.Tenant, "TRUNCATE cost.cost_entries;");

        Assert.False(update.Succeeded, "an UPDATE on cost_entries must be rejected");
        Assert.False(delete.Succeeded, "a DELETE on cost_entries must be rejected");
        Assert.False(truncate.Succeeded, "a TRUNCATE on cost_entries must be rejected");
    }

    [DockerFact]
    public async Task I02_TheTriggerStillRejectsAnUpdateForTheOwnerWithAFullGrant()
    {
        await using var scope = await OpenAsync();
        await PostAsync(scope, Accrual(scope.ProjectId, 100m, "append-2"));

        // The owner bypasses RLS and holds every privilege; only the trigger can stop it, so this is
        // the assertion that the append-only rule is not just a GRANT.
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE cost.cost_entries SET reason = 'tampered';";

        var exception = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal("23001", exception.SqlState);
    }

    // ---------- Idempotency ----------

    [DockerFact]
    public async Task I03_TheSamePostingKeyIsStoredOnceAndReportedAsZeroNew()
    {
        await using var scope = await OpenAsync();
        var draft = Accrual(scope.ProjectId, 250m, "dup-1");

        var first = await PostAsync(scope, draft);
        var second = await PostAsync(scope, draft);

        Assert.Equal(1, first.Inserted);
        Assert.Equal(0, second.Inserted);
        Assert.Equal(1L, await CountAsync(scope));

        var summary = await scope.Reader.SummaryAsync(scope.ProjectId, null);
        Assert.Equal(250m, Measure(summary, "accrued"));
    }

    // ---------- Reversal ----------

    [DockerFact]
    public async Task I04_AReversalRestoresTheTotalsAndASecondReversalIsRefused()
    {
        await using var scope = await OpenAsync();
        var entryId = (await PostAsync(scope, Accrual(scope.ProjectId, 400m, "rev-1")))
            .EntryIds.Single();

        var reversal = await InTransactionAsync(scope, () => scope.Writer.ReverseAsync(
            entryId, "wrong cost code", "manual:reversal:" + entryId.ToString("N") + ":accrued:1"));

        Assert.Equal(-400m, reversal.Amount);
        Assert.Equal(entryId, reversal.ReversesEntryId);
        Assert.Equal(0m, Measure(await scope.Reader.SummaryAsync(scope.ProjectId, null), "accrued"));

        var second = await Assert.ThrowsAsync<DomainRuleViolation>(() => InTransactionAsync(
            scope,
            () => scope.Writer.ReverseAsync(
                entryId, "again", "manual:reversal:" + entryId.ToString("N") + ":accrued:2")));

        Assert.Equal(CostErrorCodes.EntryAlreadyReversed, second.Code);
    }

    // ---------- Replay storm ----------

    [DockerFact]
    public async Task I05_TwoThousandPostingsAppliedTwiceInShuffledOrderLeaveAnExactLedger()
    {
        await using var scope = await OpenAsync();

        var drafts = Enumerable.Range(0, 1_000)
            .Select(index => Accrual(scope.ProjectId, 10m, "storm-" + index))
            .ToList();

        var firstRun = drafts.Concat(drafts)
            .OrderBy(_ => Random.Shared.Next())
            .ToList();

        var result = await PostAsync(scope, firstRun.ToArray());

        Assert.Equal(1_000, result.Inserted);
        Assert.Equal(1_000L, await CountAsync(scope));

        var totals = await scope.Reader.SummaryAsync(scope.ProjectId, null);
        Assert.Equal(10_000m, Measure(totals, "accrued"));
    }

    // ---------- Period guard and late postings ----------

    [DockerFact]
    public async Task I07_AClosedPeriodRollsThePostingForwardAndFlagsItLate()
    {
        await using var scope = await OpenAsync();
        await CloseOctoberAsync(scope);

        var result = await PostAsync(scope, Accrual(scope.ProjectId, 90m, "late-1", new DateOnly(2026, 10, 15)));

        Assert.Equal(1, result.Inserted);

        var entry = (await scope.Reader.ListAsync(
            new LedgerQuery(scope.ProjectId, null, null, null, null, null, null, 10, null))).Items.Single();

        Assert.True(entry.IsLatePosting);
        Assert.Equal(new DateOnly(2026, 10, 15), entry.OriginalPostingDate);
        Assert.Equal(11, (await scope.Db.Periods.AsNoTracking()
            .FirstAsync(p => p.Id == entry.PeriodId)).Month);
    }

    [DockerFact]
    public async Task I08_TheSuspendPolicyParksThePostingInsteadOfPostingIt()
    {
        await using var scope = await OpenAsync();
        await CloseOctoberAsync(scope);
        await scope.SetSuspendPolicyAsync();

        var result = await PostAsync(scope, Accrual(scope.ProjectId, 90m, "late-2", new DateOnly(2026, 10, 15)));

        Assert.Equal(0, result.Inserted);
        Assert.Empty(result.EntryIds);
        Assert.Single(result.SuspenseIds);
        Assert.True(result.IsSuspended);

        Assert.Equal(0L, await CountAsync(scope));
        Assert.Equal(1L, await CountAsync(scope, suspense: true));
    }

    [DockerFact]
    public async Task I09_AfterAReopenThePostingLandsInItsOwnMonthAgain()
    {
        await using var scope = await OpenAsync();
        var period = await CloseOctoberAsync(scope);

        Assert.True((await scope.Periods.ReopenAsync(period, Closer, "late invoice", null)).IsSuccess);

        var entryId = (await PostAsync(
            scope, Accrual(scope.ProjectId, 70m, "reopen-1", new DateOnly(2026, 10, 20)))).EntryIds.Single();

        var entry = await scope.Db.Entries.AsNoTracking().FirstAsync(e => e.Id == entryId);

        Assert.Equal(period, entry.PeriodId);
        Assert.False(entry.IsLatePosting);
    }

    // ---------- Posting vs close ----------

    [DockerFact]
    public async Task I10_ACloseThatCommitsFirstMakesTheConcurrentPostingLate()
    {
        await using var scope = await OpenAsync();
        var period = (await scope.Periods.GetOrCreateAsync(scope.ProjectId, 2026, 10, Preparer)).Value;
        await scope.Periods.PrepareAsync(period.Id, Preparer, null);

        // The close holds the period row exclusively; the posting that follows must see the closed
        // status under FOR SHARE and move to the next open month instead of entering the signed month.
        Assert.True((await scope.Periods.CloseAsync(period.Id, Closer, null)).IsSuccess);

        var entryId = (await PostAsync(
            scope, Accrual(scope.ProjectId, 55m, "race-1", new DateOnly(2026, 10, 2)))).EntryIds.Single();

        var entry = await scope.Db.Entries.AsNoTracking().FirstAsync(e => e.Id == entryId);

        Assert.NotEqual(period.Id, entry.PeriodId);
        Assert.True(entry.IsLatePosting);

        var inClosed = await scope.Db.Entries.AsNoTracking()
            .CountAsync(e => e.PeriodId == period.Id);

        Assert.Equal(0, inClosed);
    }

    // ---------- Measures, VAT and the golden numbers ----------

    [DockerFact]
    public async Task I11_VatStaysInItsOwnColumnAndNeverJoinsAMeasure()
    {
        await using var scope = await OpenAsync();

        await PostAsync(scope, new LedgerEntryDraft(
            scope.ProjectId, null, null, "material", CostMeasure.Invoiced, EntryKind.Invoice,
            1_000m, Project, 1m, VatAmountBase: 150m,
            new DateOnly(2026, 10, 10), "supplier_invoice", Guid.CreateVersion7(), null, 1,
            "inv:vat:1:invoiced"));

        var summary = await scope.Reader.SummaryAsync(scope.ProjectId, null);

        Assert.Equal(1_000m, Measure(summary, "invoiced"));
        Assert.DoesNotContain(summary.ByMeasure, row => row.AmountBase == 1_150m);

        var vat = await scope.Db.Database
            .SqlQuery<decimal>($"SELECT vat_amount_base AS \"Value\" FROM cost.cost_entries")
            .SingleAsync();

        Assert.Equal(150m, vat);
    }

    [DockerFact]
    public async Task I12_TheGoldenFiveStatesStayApart()
    {
        await using var scope = await OpenAsync();

        await PostAsync(scope,
            new LedgerEntryDraft(scope.ProjectId, null, null, "material", CostMeasure.Committed,
                EntryKind.Commitment, 900_000m, Project, 1m, 0m, new DateOnly(2026, 10, 1),
                "purchase_order", Guid.CreateVersion7(), null, 1, "po:golden:1:committed"),
            new LedgerEntryDraft(scope.ProjectId, null, null, "material", CostMeasure.Accrued,
                EntryKind.Accrual, 540_000m, Project, 1m, 0m, new DateOnly(2026, 10, 2),
                "goods_receipt", Guid.CreateVersion7(), null, 1, "grn:golden:1:accrued"),
            new LedgerEntryDraft(scope.ProjectId, null, null, "material", CostMeasure.Invoiced,
                EntryKind.Invoice, 450_000m, Project, 1m, 0m, new DateOnly(2026, 10, 3),
                "supplier_invoice", Guid.CreateVersion7(), null, 1, "inv:golden:1:invoiced"),
            new LedgerEntryDraft(scope.ProjectId, null, null, "material", CostMeasure.Paid,
                EntryKind.Payment, 300_000m, Project, 1m, 0m, new DateOnly(2026, 10, 4),
                "payment", Guid.CreateVersion7(), null, 1, "pay:golden:1:paid"));

        var summary = await scope.Reader.SummaryAsync(scope.ProjectId, null);

        Assert.Equal(900_000m, Measure(summary, "committed"));
        Assert.Equal(540_000m, Measure(summary, "accrued"));
        Assert.Equal(450_000m, Measure(summary, "invoiced"));
        Assert.Equal(300_000m, Measure(summary, "paid"));
        Assert.Equal(360_000m, summary.OpenCommitment);
        Assert.Equal(240_000m, summary.AccruedNotPaid);
    }

    [DockerFact]
    public async Task I06_AnUnallocatedEntryIsPostedAndListedSeparately()
    {
        await using var scope = await OpenAsync();

        await PostAsync(scope, Accrual(scope.ProjectId, 75m, "unallocated-1"));

        var page = await scope.Reader.ListAsync(
            new LedgerQuery(scope.ProjectId, null, null, null, null, null, null, 10, null));

        Assert.Single(page.Items);
        Assert.Null(page.Items[0].WorkPackageId);
        Assert.Null(page.Items[0].CostCodeId);
        Assert.Equal("unclassified", page.Items[0].CostCategory);
    }

    // ---------- The close snapshot ----------

    [DockerFact]
    public async Task I13_TheSnapshotCarriesTheRealTotalsAndStaysFrozenAfterAReclose()
    {
        await using var scope = await OpenAsync();
        await PostAsync(scope, Accrual(scope.ProjectId, 1_000m, "snap-1", new DateOnly(2026, 10, 5)));

        var period = (await scope.Periods.GetOrCreateAsync(scope.ProjectId, 2026, 10, Preparer)).Value;
        await scope.Periods.PrepareAsync(period.Id, Preparer, null);
        await scope.Periods.CloseAsync(period.Id, Closer, null);

        var versionOne = await ReadSnapshotTotalsAsync(scope, period.Id, 1);
        Assert.Contains("\"accrued\"", versionOne, StringComparison.Ordinal);
        Assert.Contains("1000", versionOne, StringComparison.Ordinal);

        await scope.Periods.ReopenAsync(period.Id, Closer, "late invoice", null);
        await PostAsync(scope, Accrual(scope.ProjectId, 250m, "snap-2", new DateOnly(2026, 10, 6)));
        await scope.Periods.CloseAsync(period.Id, Guid.CreateVersion7(), null);

        var versionTwo = await ReadSnapshotTotalsAsync(scope, period.Id, 2);
        var frozen = await ReadSnapshotTotalsAsync(scope, period.Id, 1);

        Assert.Equal(versionOne, frozen);
        Assert.NotEqual(versionOne, versionTwo);
        Assert.Contains("1250", versionTwo, StringComparison.Ordinal);
    }

    // ---------- Transaction requirement, FX and concurrency ----------

    [DockerFact]
    public async Task I14_AWriterOutsideATransactionRefusesAndWritesNothing()
    {
        await using var scope = await OpenAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            scope.Writer.PostAsync([Accrual(scope.ProjectId, 10m, "tx-1")]));

        Assert.Equal(CostErrorCodes.LedgerOutsideTransaction, error.Message);
        Assert.Equal(0L, await CountAsync(scope));
    }

    [DockerFact]
    public async Task I16_ForeignCurrencyNeedsARateAndIsConvertedOnce()
    {
        await using var scope = await OpenAsync();

        var withoutRate = Accrual(scope.ProjectId, 100m, "fx-1") with
        {
            Currency = "USD",
            FxRate = null
        };

        var error = await Assert.ThrowsAsync<DomainRuleViolation>(() => PostAsync(scope, withoutRate));
        Assert.Equal(CostErrorCodes.FxRateRequired, error.Code);

        var withRate = withoutRate with { FxRate = 3.75m, PostingKey = "manual:fx-2:accrued:1" };
        var entryId = (await PostAsync(scope, withRate)).EntryIds.Single();

        var entry = await scope.Db.Entries.AsNoTracking().FirstAsync(e => e.Id == entryId);

        Assert.Equal(375m, entry.AmountBase);
    }

    [DockerFact]
    public async Task C01_OneHundredParallelPostingsWithThirtyPercentDuplicatesStoreExactlySeventy()
    {
        await using var scope = await OpenAsync();

        var drafts = Enumerable.Range(0, 100)
            .Select(index => Accrual(scope.ProjectId, 1m, "par-" + (index % 70)))
            .ToList();

        // Twenty connections, five postings each: enough real concurrency to race the unique index
        // without exhausting the server's connection slots.
        var tasks = Enumerable.Range(0, 20).Select(async worker =>
        {
            await using var parallel = await OpenAsync(scope.Tenant, seed: false);

            var total = 0;

            foreach (var draft in drafts.Skip(worker * 5).Take(5))
            {
                total += (await PostAsync(parallel, draft)).Inserted;
            }

            return total;
        });

        var results = await Task.WhenAll(tasks);

        Assert.Equal(70, results.Sum());
        Assert.Equal(70L, await CountAsync(scope));
    }

    // ---------- helpers ----------

    private static decimal Measure(LedgerSummary summary, string measure) =>
        summary.ByMeasure.FirstOrDefault(row => row.Measure == measure)?.AmountBase ?? 0m;

    private static LedgerEntryDraft Accrual(
        Guid projectId, decimal amount, string discriminator, DateOnly? postingDate = null) => new(
        projectId,
        WorkPackageId: null,
        CostCodeId: null,
        CostCategory: "unclassified",
        CostMeasure.Accrued,
        EntryKind.ManualAccrual,
        amount,
        Project,
        FxRate: 1m,
        VatAmountBase: 0m,
        PostingDate: postingDate ?? new DateOnly(2026, 11, 5),
        SourceType: "manual",
        SourceId: Guid.CreateVersion7(),
        SourceLineId: null,
        SourceVersion: 1,
        PostingKey: "manual:" + discriminator + ":accrued:1");

    private static async Task<PostingResult> PostAsync(LedgerScope scope, params LedgerEntryDraft[] drafts) =>
        await InTransactionAsync(scope, () => scope.Writer.PostAsync(drafts));

    private static async Task<T> InTransactionAsync<T>(LedgerScope scope, Func<Task<T>> action)
    {
        await using var transaction = await scope.Db.Database.BeginTransactionAsync();

        var result = await action();

        await transaction.CommitAsync();

        return result;
    }

    private static async Task<Guid> CloseOctoberAsync(LedgerScope scope)
    {
        var period = (await scope.Periods.GetOrCreateAsync(scope.ProjectId, 2026, 10, Preparer)).Value;
        Assert.True((await scope.Periods.PrepareAsync(period.Id, Preparer, null)).IsSuccess);

        var closed = await scope.Periods.CloseAsync(period.Id, Closer, null);
        Assert.True(closed.IsSuccess);

        return period.Id;
    }

    private static Task<long> CountAsync(LedgerScope scope, bool suspense = false) => suspense
        ? scope.Db.PostingSuspenses.LongCountAsync()
        : scope.Db.Entries.LongCountAsync();

    private static async Task<string> ReadSnapshotTotalsAsync(LedgerScope scope, Guid periodId, int version) =>
        await scope.Db.Database
            .SqlQuery<string>($"""
                SELECT totals::text AS "Value"
                FROM cost.period_snapshots
                WHERE period_id = {periodId} AND snapshot_version = {version}
                """)
            .SingleAsync();

    private async Task<long> CountAsTenantAsync(TenantId tenant, string table)
    {
        await using var connection = new NpgsqlConnection(fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
            setTenant.Parameters.AddWithValue("tenantId", tenant.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT count(*) FROM {table};";

        return Convert.ToInt64(await command.ExecuteScalarAsync(),
            System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<(bool Succeeded, string? Error)> TryRawAsync(TenantId tenant, string sql)
    {
        await using var connection = new NpgsqlConnection(fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
            setTenant.Parameters.AddWithValue("tenantId", tenant.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
            return (true, null);
        }
        catch (PostgresException exception)
        {
            return (false, exception.MessageText);
        }
    }

    private async Task<LedgerScope> OpenAsync(TenantId? tenant = null, bool seed = true)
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
        var resolved = tenant ?? TenantId.New();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(resolved);

        var references = seed || tenant is null
            ? await fixture.SeedCoreReferencesAsync(resolved)
            : await fixture.FindCoreReferencesAsync(resolved);

        return new LedgerScope(
            provider,
            scope,
            resolved,
            references.ProjectId,
            scope.ServiceProvider.GetRequiredService<CostDbContext>(),
            scope.ServiceProvider.GetRequiredService<ILedgerWriter>(),
            scope.ServiceProvider.GetRequiredService<ILedgerReader>(),
            scope.ServiceProvider.GetRequiredService<ICostPeriodService>(),
            fixture);
    }

    private sealed class AnonymousUserContext : IUserContext
    {
        public Guid? UserId => null;

        public bool IsAuthenticated => false;
    }

    private sealed class LedgerScope(
        ServiceProvider provider,
        AsyncServiceScope scope,
        TenantId tenant,
        Guid projectId,
        CostDbContext db,
        ILedgerWriter writer,
        ILedgerReader reader,
        ICostPeriodService periods,
        CostPostgresFixture fixture) : IAsyncDisposable
    {
        public TenantId Tenant { get; } = tenant;

        public Guid ProjectId { get; } = projectId;

        public CostDbContext Db { get; } = db;

        public ILedgerWriter Writer { get; } = writer;

        public ILedgerReader Reader { get; } = reader;

        public ICostPeriodService Periods { get; } = periods;

        public async Task SetSuspendPolicyAsync()
        {
            await using var connection = new NpgsqlConnection(fixture.AppBuilder().ConnectionString);
            await connection.OpenAsync();

            await using (var setTenant = connection.CreateCommand())
            {
                setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
                setTenant.Parameters.AddWithValue("tenantId", Tenant.Value.ToString());
                await setTenant.ExecuteNonQueryAsync();
            }

            await using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO cost.cost_settings
                    (id, tenant_id, late_posting_policy, created_at, updated_at)
                VALUES (@id, @tenantId, 'suspend', now(), now())
                ON CONFLICT (tenant_id) DO UPDATE SET late_posting_policy = 'suspend';
                """;
            command.Parameters.AddWithValue("id", Guid.CreateVersion7());
            command.Parameters.AddWithValue("tenantId", Tenant.Value);

            await command.ExecuteNonQueryAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
