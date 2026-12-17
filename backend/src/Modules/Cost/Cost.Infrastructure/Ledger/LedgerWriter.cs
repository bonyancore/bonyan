using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Contracts.Periods;
using Construction.Cost.Core.Application.Ledger;
using Construction.Cost.Core.Domain.Ledger;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Ledger;

/// <summary>
/// The one writer of <c>cost.cost_entries</c> (CST-202). It refuses to run outside the caller's
/// transaction, resolves and locks the period through <see cref="ICostPeriodGuard"/>, inserts with
/// <c>ON CONFLICT (tenant_id, posting_key) DO NOTHING</c> so a retried event is stored once, and parks a
/// posting in suspense when the tenant's policy says a closed month must not receive it.
/// </summary>
internal sealed class LedgerWriter(
    CostDbContext db,
    ICostPeriodGuard guard,
    ITenantBaseCurrency baseCurrency,
    ITenantContext tenantContext,
    IClock clock) : ILedgerWriter
{
    public async Task<PostingResult> PostAsync(
        IReadOnlyList<LedgerEntryDraft> entries,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return await PostCoreAsync(entries, forcedPeriodId: null, cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task<PostingResult> PostToPeriodAsync(
        IReadOnlyList<LedgerEntryDraft> entries,
        Guid forcedPeriodId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return await PostCoreAsync(entries, forcedPeriodId, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<LedgerEntryDto> ReverseAsync(
        Guid entryId,
        string reason,
        string postingKey,
        CancellationToken cancellationToken = default)
    {
        EnsureTransaction();

        var original = await db.Entries
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == entryId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new DomainRuleViolation(CostErrorCodes.EntryNotFound);

        var alreadyReversed = await db.Entries
            .AsNoTracking()
            .AnyAsync(e => e.ReversesEntryId == entryId, cancellationToken)
            .ConfigureAwait(false);

        if (alreadyReversed)
        {
            throw new DomainRuleViolation(CostErrorCodes.EntryAlreadyReversed);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainRuleViolation(CostErrorCodes.ReasonRequired);
        }

        var draft = new LedgerEntryDraft(
            original.ProjectId,
            original.WorkPackageId,
            original.CostCodeId,
            original.CostCategory,
            original.Measure,
            EntryKind.Reversal,
            -original.Amount,
            original.Currency,
            original.FxRate,
            original.VatAmountBase,
            original.PostingDate,
            original.SourceType,
            original.SourceId,
            original.SourceLineId,
            original.SourceVersion,
            postingKey,
            original.GroupId,
            reason,
            ReversesEntryId: original.Id);

        var result = await PostCoreAsync([draft], original.PeriodId, cancellationToken)
            .ConfigureAwait(false);

        if (result.EntryIds.Count == 0)
        {
            // The posting key already existed: the caller retried its own reversal.
            var existing = await db.Entries
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.PostingKey == postingKey, cancellationToken)
                .ConfigureAwait(false);

            return existing is null
                ? throw new DomainRuleViolation(CostErrorCodes.EntryAlreadyReversed)
                : ToDto(existing);
        }

        var created = await db.Entries
            .AsNoTracking()
            .FirstAsync(e => e.Id == result.EntryIds[0], cancellationToken)
            .ConfigureAwait(false);

        return ToDto(created);
    }

    private async Task<PostingResult> PostCoreAsync(
        IReadOnlyList<LedgerEntryDraft> entries,
        Guid? forcedPeriodId,
        CancellationToken cancellationToken)
    {
        EnsureTransaction();

        if (!tenantContext.HasTenant)
        {
            throw new DomainRuleViolation(CostErrorCodes.LedgerTenantRequired);
        }

        var tenant = tenantContext.Current;
        var baseMoney = await baseCurrency.GetAsync(cancellationToken).ConfigureAwait(false);
        var inserted = new List<Guid>();
        var suspended = new List<Guid>();
        var now = clock.UtcNow;

        // Validate the whole batch before touching the database: a producer cannot half-post.
        foreach (var draft in entries)
        {
            LedgerRules.Validate(draft, baseMoney);
        }

        foreach (var draft in entries)
        {
            var fxRate = LedgerRules.ResolveFxRate(draft.Currency, draft.FxRate, baseMoney);

            var placement = forcedPeriodId is { } forced
                ? new Placement(forced, IsLatePosting: false, IsSuspended: false)
                : await PlaceAsync(draft, cancellationToken).ConfigureAwait(false);

            if (placement.IsSuspended)
            {
                var parked = PostingSuspense.Park(
                    Guid.CreateVersion7(),
                    tenant,
                    draft,
                    placement.PeriodId == Guid.Empty ? null : placement.PeriodId,
                    now);
                db.PostingSuspenses.Add(parked);

                try
                {
                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    suspended.Add(parked.Id);
                }
                catch (DbUpdateException exception) when (IsUniqueViolation(exception))
                {
                    // The same posting is already parked; nothing new to record.
                    db.Entry(parked).State = EntityState.Detached;
                }

                continue;
            }

            var entry = CostEntry.Create(
                Guid.CreateVersion7(),
                tenant,
                draft,
                placement.PeriodId,
                fxRate,
                now,
                placement.IsLatePosting,
                placement.IsLatePosting ? draft.PostingDate : null);

            var insertedIds = await InsertAsync(entry, cancellationToken).ConfigureAwait(false);
            inserted.AddRange(insertedIds);
        }

        return new PostingResult(inserted.Count, inserted, suspended, suspended.Count > 0 && inserted.Count == 0);
    }

    /// <summary>
    /// Resolves the month the posting lands in and takes <c>FOR SHARE</c> on its period row. The row is
    /// locked before the status is trusted, so a close that commits between the guard's read and this
    /// write cannot let an entry into a closed month (the close holds an exclusive row lock; this read
    /// waits, then sees the new status and re-resolves).
    /// </summary>
    private async Task<Placement> PlaceAsync(LedgerEntryDraft draft, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var resolution = await guard
                .ResolvePostingPeriodAsync(draft.ProjectId, draft.PostingDate, cancellationToken)
                .ConfigureAwait(false);

            if (resolution.IsSuspended)
            {
                return new Placement(
                    resolution.PeriodId ?? Guid.Empty,
                    resolution.IsLatePosting,
                    IsSuspended: true);
            }

            var periodId = await EnsurePeriodRowAsync(
                draft.ProjectId, resolution.Period, resolution.PeriodId, cancellationToken)
                .ConfigureAwait(false);

            var (lockedId, status) = await LockPeriodAsync(periodId, cancellationToken)
                .ConfigureAwait(false);

            if (status is "open" or "reopened")
            {
                return new Placement(lockedId, resolution.IsLatePosting, IsSuspended: false);
            }

            // The period closed while this posting was in flight; ask the policy again.
        }

        throw new DomainRuleViolation(CostErrorCodes.PeriodClosed);
    }

    private async Task<Guid> EnsurePeriodRowAsync(
        Guid projectId,
        CostPeriodKey key,
        Guid? resolvedId,
        CancellationToken cancellationToken)
    {
        if (resolvedId is { } existing)
        {
            return existing;
        }

        var tenantId = tenantContext.Current.Value;

        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO cost.cost_periods
                (id, tenant_id, project_id, year, month, status, snapshot_version, created_at, updated_at)
            VALUES
                ({Guid.CreateVersion7()}, {tenantId}, {projectId}, {key.Year}, {key.Month},
                 'open', 0, now(), now())
            ON CONFLICT (tenant_id, project_id, year, month) DO NOTHING
            """, cancellationToken).ConfigureAwait(false);

        var id = await db.Database
            .SqlQuery<Guid>($"""
                SELECT id AS "Value"
                FROM cost.cost_periods
                WHERE tenant_id = {tenantId}
                  AND project_id = {projectId}
                  AND year = {key.Year}
                  AND month = {key.Month}
                """)
            .FirstAsync(cancellationToken)
            .ConfigureAwait(false);

        return id;
    }

    private async Task<(Guid Id, string Status)> LockPeriodAsync(Guid periodId, CancellationToken cancellationToken)
    {
        var probe = await db.Database
            .SqlQuery<string>($"""
                SELECT (id::text || '|' || status) AS "Value"
                FROM cost.cost_periods
                WHERE id = {periodId}
                FOR SHARE
                """)
            .FirstAsync(cancellationToken)
            .ConfigureAwait(false);

        var separator = probe.IndexOf('|', StringComparison.Ordinal);

        return (Guid.Parse(probe[..separator]), probe[(separator + 1)..]);
    }

    /// <summary>
    /// Inserts one entry. <c>ON CONFLICT DO NOTHING</c> is the idempotency: a producer that retries the
    /// same posting key gets zero rows back and the caller learns nothing was new.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> InsertAsync(CostEntry entry, CancellationToken cancellationToken)
    {
        var tenantId = entry.TenantId.Value;

        return await db.Database.SqlQuery<Guid>($"""
            INSERT INTO cost.cost_entries
                (id, tenant_id, project_id, work_package_id, cost_code_id, cost_category, measure,
                 entry_kind, amount, currency, fx_rate, amount_base, vat_amount_base, posting_date,
                 original_posting_date, is_late_posting, period_id, source_type, source_id,
                 source_line_id, source_version, posting_key, reverses_entry_id, group_id, reason,
                 created_at)
            VALUES
                ({entry.Id}, {tenantId}, {entry.ProjectId}, {entry.WorkPackageId}::uuid,
                 {entry.CostCodeId}::uuid, {entry.CostCategory}::text, {entry.Measure.ToWireName()},
                 {entry.Kind.ToWireName()}, {entry.Amount}, {entry.Currency}, {entry.FxRate},
                 {entry.AmountBase}, {entry.VatAmountBase}, {entry.PostingDate},
                 {entry.OriginalPostingDate}::date, {entry.IsLatePosting}, {entry.PeriodId},
                 {entry.SourceType}, {entry.SourceId}, {entry.SourceLineId}::uuid,
                 {entry.SourceVersion}, {entry.PostingKey}, {entry.ReversesEntryId}::uuid,
                 {entry.GroupId}::uuid, {entry.Reason}::text, {entry.CreatedAt})
            ON CONFLICT (tenant_id, posting_key) DO NOTHING
            RETURNING id AS "Value"
            """)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private void EnsureTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(CostErrorCodes.LedgerOutsideTransaction);
        }
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException { SqlState: "23505" };

    private static LedgerEntryDto ToDto(CostEntry entry) => new(
        entry.Id,
        entry.ProjectId,
        entry.WorkPackageId,
        entry.CostCodeId,
        entry.CostCategory,
        entry.Measure.ToWireName(),
        entry.Kind.ToWireName(),
        entry.Amount,
        entry.Currency,
        entry.FxRate,
        entry.AmountBase,
        entry.VatAmountBase,
        entry.PostingDate,
        entry.OriginalPostingDate,
        entry.IsLatePosting,
        entry.PeriodId,
        entry.SourceType,
        entry.SourceId,
        entry.SourceLineId,
        entry.SourceVersion,
        entry.PostingKey,
        entry.ReversesEntryId,
        entry.GroupId,
        entry.Reason);

    private sealed record Placement(Guid PeriodId, bool IsLatePosting, bool IsSuspended);
}
