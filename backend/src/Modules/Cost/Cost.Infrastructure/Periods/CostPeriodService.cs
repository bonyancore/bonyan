using System.Text.Json;
using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Contracts.Periods;
using Construction.Cost.Core.Application.Periods;
using Construction.Cost.Core.Domain.Periods;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Periods;

/// <summary>
/// Period use cases (CST-205): get-or-create, prepare, close and reopen. Every state change is a
/// conditional update inside a transaction, so two simultaneous closes resolve to exactly one winner
/// (spec 08 §5.4).
/// </summary>
internal sealed class CostPeriodService(
    CostDbContext db,
    ITenantContext tenantContext,
    ILedgerReader ledger,
    IClock clock) : ICostPeriodService
{
    public async Task<Result<CostPeriodDto>> GetAsync(
        Guid id, CancellationToken cancellationToken = default)
    {
        var period = await db.Periods
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            .ConfigureAwait(false);

        return period is null
            ? Result.Failure<CostPeriodDto>(NotFound())
            : Result.Success(ToDto(period));
    }

    public async Task<Result<IReadOnlyList<CostPeriodDto>>> ListAsync(
        Guid projectId, int? year, CancellationToken cancellationToken = default)
    {
        var query = db.Periods.AsNoTracking().Where(p => p.ProjectId == projectId);

        if (year is { } y)
        {
            query = query.Where(p => p.Year == y);
        }

        var periods = await query
            .OrderBy(p => p.Year).ThenBy(p => p.Month)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<CostPeriodDto>>(periods.Select(ToDto).ToList());
    }

    /// <summary>
    /// Returns the period for a month, creating it open if it does not exist. The insert uses
    /// ON CONFLICT DO NOTHING so 50 parallel callers still produce one row.
    /// </summary>
    public async Task<Result<CostPeriodDto>> GetOrCreateAsync(
        Guid projectId, int year, int month, Guid actorId, CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty)
        {
            return Result.Failure<CostPeriodDto>(Error.Validation(
                CostErrorCodes.PeriodProjectRequired, "cost.error.period_project_required"));
        }

        PeriodKey key;

        try
        {
            key = PeriodKey.FromYearMonth(year, month);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Result.Failure<CostPeriodDto>(Error.Validation(
                CostErrorCodes.InvalidStateTransition, "cost.error.invalid_state_transition"));
        }

        var existing = await FindAsync(projectId, key, cancellationToken).ConfigureAwait(false);

        if (existing is not null)
        {
            return Result.Success(ToDto(existing));
        }

        var tenant = tenantContext.Current;
        var created = CostPeriod.Create(Guid.CreateVersion7(), tenant, projectId, key);
        created.CreatedBy = actorId;
        created.CreatedAt = clock.UtcNow.UtcDateTime;
        created.UpdatedBy = actorId;
        created.UpdatedAt = clock.UtcNow.UtcDateTime;

        db.Periods.Add(created);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ToDto(created));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            // Another caller created the same month first; theirs is the row.
            db.Entry(created).State = EntityState.Detached;
            var winner = await FindAsync(projectId, key, cancellationToken).ConfigureAwait(false);

            return winner is null
                ? Result.Failure<CostPeriodDto>(Error.Conflict(
                    CostErrorCodes.InvalidStateTransition, "cost.error.invalid_state_transition"))
                : Result.Success(ToDto(winner));
        }
    }

    public Task<Result<CostPeriodDto>> PrepareAsync(
        Guid id, Guid actorId, uint? expectedRowVersion, CancellationToken cancellationToken = default) =>
        TransitionAsync(id, expectedRowVersion, period => period.Prepare(actorId, clock.UtcNow), cancellationToken);

    public async Task<Result<CostPeriodDto>> CloseAsync(
        Guid id, Guid actorId, uint? expectedRowVersion, CancellationToken cancellationToken = default)
    {
        var hasParkedSuspense = await db.PostingSuspenses
            .AsNoTracking()
            .AnyAsync(s => s.PeriodId == id, cancellationToken)
            .ConfigureAwait(false);

        if (hasParkedSuspense)
        {
            return Result.Failure<CostPeriodDto>(Error.Conflict(
                CostErrorCodes.PeriodHasParkedSuspense, "cost.error.period_has_parked_suspense"));
        }

        return await TransitionAsync(
            id, expectedRowVersion, period => period.Close(actorId, clock.UtcNow), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Reopens a closed period. Only the latest closed period of the project may be reopened, so a
    /// later closed month cannot be skipped over (spec 08 §5.4).
    /// </summary>
    public async Task<Result<CostPeriodDto>> ReopenAsync(
        Guid id, Guid actorId, string? reason, uint? expectedRowVersion,
        CancellationToken cancellationToken = default)
    {
        var period = await db.Periods.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (period is null)
        {
            return Result.Failure<CostPeriodDto>(NotFound());
        }

        if (expectedRowVersion is { } expected && period.RowVersion != expected)
        {
            return Result.Failure<CostPeriodDto>(StaleVersion());
        }

        var latestClosed = await db.Periods
            .AsNoTracking()
            .Where(p => p.ProjectId == period.ProjectId && p.Status == CostPeriodStatus.Closed)
            .OrderByDescending(p => p.Year).ThenByDescending(p => p.Month)
            .Select(p => p.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (latestClosed != Guid.Empty && latestClosed != period.Id)
        {
            return Result.Failure<CostPeriodDto>(Error.Conflict(
                CostErrorCodes.PeriodReopenOrder, "cost.error.period_reopen_order"));
        }

        return await TransitionAsync(
            id, null, p => p.Reopen(actorId, reason, clock.UtcNow), cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<CostPeriodDto>> TransitionAsync(
        Guid id, uint? expectedRowVersion, Action<CostPeriod> transition,
        CancellationToken cancellationToken)
    {
        var period = await db.Periods.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (period is null)
        {
            return Result.Failure<CostPeriodDto>(NotFound());
        }

        if (expectedRowVersion is { } expected && period.RowVersion != expected)
        {
            return Result.Failure<CostPeriodDto>(StaleVersion());
        }

        try
        {
            transition(period);
        }
        catch (DomainRuleViolation violation)
        {
            return Result.Failure<CostPeriodDto>(FromDomain(violation));
        }

        period.UpdatedAt = clock.UtcNow.UtcDateTime;

        // A close writes the snapshot row in the same transaction as the status change, so the
        // signed-off totals and the closed status can never disagree.
        if (period.Status == CostPeriodStatus.Closed && period.ClosedBy is { } closedBy
            && period.ClosedAt is { } closedAt)
        {
            // CST-202's final slice: the snapshot holds the ledger's real per-measure figures at the
            // moment of the close, in the same transaction as the status change.
            var totals = await SerializeTotalsAsync(period, cancellationToken).ConfigureAwait(false);

            db.PeriodSnapshots.Add(PeriodSnapshot.Create(
                Guid.CreateVersion7(),
                period.TenantId,
                period.Id,
                period.SnapshotVersion,
                closedBy,
                closedAt,
                totals));
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<CostPeriodDto>(StaleVersion());
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            // Two simultaneous closes: the unique snapshot index lets exactly one through.
            return Result.Failure<CostPeriodDto>(Error.Conflict(
                CostErrorCodes.InvalidStateTransition, "cost.error.invalid_state_transition"));
        }

        return Result.Success(ToDto(period));
    }

    /// <summary>
    /// The close totals: one figure per measure plus the two derived figures the spec names (open
    /// commitment and accrued-not-paid). Written as JSON so an older snapshot keeps the exact numbers it
    /// was signed off on, and no property ever adds the four measures together.
    /// </summary>
    private async Task<string> SerializeTotalsAsync(CostPeriod period, CancellationToken cancellationToken)
    {
        var summary = await ledger.SummaryAsync(period.ProjectId, period.Id, cancellationToken)
            .ConfigureAwait(false);

        return JsonSerializer.Serialize(new
        {
            currency = summary.Currency,
            byMeasure = summary.ByMeasure.Select(row => new
            {
                measure = row.Measure,
                amountBase = row.AmountBase,
                entryCount = row.EntryCount
            }),
            byCategory = summary.ByCategory.Select(row => new
            {
                category = row.Category,
                measure = row.Measure,
                amountBase = row.AmountBase,
                entryCount = row.EntryCount
            }),
            openCommitment = summary.OpenCommitment,
            accruedNotPaid = summary.AccruedNotPaid
        });
    }

    private Task<CostPeriod?> FindAsync(Guid projectId, PeriodKey key, CancellationToken cancellationToken) =>
        db.Periods.FirstOrDefaultAsync(
            p => p.ProjectId == projectId && p.Year == key.Year && p.Month == key.Month,
            cancellationToken);

    private static CostPeriodDto ToDto(CostPeriod period) => new(
        period.Id,
        period.ProjectId,
        period.Year,
        period.Month,
        period.Status.ToWireName(),
        period.PreparedBy,
        period.PreparedAt,
        period.ClosedBy,
        period.ClosedAt,
        period.ReopenedBy,
        period.ReopenedAt,
        period.ReopenReason,
        period.SnapshotVersion,
        unchecked((int)period.RowVersion));

    private static Error NotFound() =>
        Error.NotFound(CostErrorCodes.PeriodNotFound, "cost.error.period_not_found");

    private static Error StaleVersion() =>
        Error.PreconditionFailed("platform.precondition_failed", "platform.error.precondition_failed");

    private static Error FromDomain(DomainRuleViolation violation) => violation.Code switch
    {
        CostErrorCodes.PeriodNotFound => NotFound(),
        CostErrorCodes.PeriodClosed => Error.Conflict(violation.Code, "cost.error.period_closed"),
        CostErrorCodes.PeriodSod => Error.Conflict(violation.Code, "cost.error.period_sod"),
        CostErrorCodes.PeriodReopenOrder => Error.Conflict(violation.Code, "cost.error.period_reopen_order"),
        CostErrorCodes.PeriodAlreadyPrepared => Error.Conflict(violation.Code, "cost.error.period_already_prepared"),
        CostErrorCodes.ReasonRequired => Error.Validation(violation.Code, "cost.error.reason_required"),
        _ => Error.Conflict(violation.Code, "cost.error.invalid_state_transition")
    };

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException { SqlState: "23505" };
}
