using Construction.Cost.Contracts;
using Construction.Cost.Contracts.EarnedValue;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Core.Application.EarnedValue;
using Construction.Cost.Core.Application.Ledger;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Core.Domain.EarnedValue;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.EarnedValue;

/// <summary>
/// Reads real Cost data — the current approved budget for BAC and the accrued ledger for AC — and the
/// verified progress projection that the Planning event fills, then applies
/// <see cref="EarnedValueProjection"/>. Planned value stays null because no planning schedule baseline
/// is published on main yet (BR-CST-31); the result names that missing input instead of guessing.
/// </summary>
internal sealed class EarnedValueService(
    CostDbContext db,
    ITenantContext tenantContext,
    ITenantBaseCurrency baseCurrency,
    IClock clock) : IEarnedValueService
{
    private const int MaxCurvePoints = 60;

    public async Task<Result<EarnedValueView>> GetAsync(
        EarnedValueQuery query,
        bool includeAmounts,
        CancellationToken cancellationToken = default)
    {
        var computation = await ComputeAsync(query, cancellationToken).ConfigureAwait(false);

        return computation.IsSuccess
            ? Result.Success(ToView(query, computation.Value, includeAmounts))
            : Result.Failure<EarnedValueView>(computation.Error);
    }

    public async Task<Result<SCurveView>> GetCurveAsync(
        EarnedValueQuery query,
        DateOnly to,
        bool includeAmounts,
        CancellationToken cancellationToken = default)
    {
        if (to < query.StatusDate)
        {
            return Result.Failure<SCurveView>(Error.Validation(
                CostErrorCodes.EarnedValueRangeInvalid, "cost.error.earned_value_range_invalid"));
        }

        var dates = CurveDates(query.StatusDate, to);
        var points = new List<SCurvePoint>(dates.Count);
        IReadOnlyList<string> missing = Array.Empty<string>();

        foreach (var date in dates)
        {
            var computation = await ComputeAsync(
                query with { StatusDate = date }, cancellationToken).ConfigureAwait(false);

            if (!computation.IsSuccess)
            {
                return Result.Failure<SCurveView>(computation.Error);
            }

            var value = computation.Value;
            missing = value.Value.MissingInputs;
            points.Add(new SCurvePoint(
                date,
                includeAmounts ? value.Value.Pv : null,
                includeAmounts ? value.Value.Ev : null,
                includeAmounts ? value.AccruedCost : null));
        }

        return Result.Success(new SCurveView(
            query.ProjectId,
            query.WorkPackageId,
            query.StatusDate,
            to,
            EarnedValueProjection.FormulaVersion,
            points,
            missing));
    }

    public async Task<Result<EarnedValueSnapshotDto>> CreateSnapshotAsync(
        EarnedValueQuery query,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var computation = await ComputeAsync(query, cancellationToken).ConfigureAwait(false);

        if (!computation.IsSuccess)
        {
            return Result.Failure<EarnedValueSnapshotDto>(computation.Error);
        }

        var existing = await FindSnapshotAsync(query, cancellationToken).ConfigureAwait(false);

        if (existing is not null)
        {
            return Result.Success(ToDto(existing, includeAmounts: true));
        }

        var value = computation.Value;
        var snapshot = EarnedValueSnapshot.Create(
            Ids.New(),
            tenantContext.Current,
            query.ProjectId,
            query.WorkPackageId,
            query.StatusDate,
            value.BudgetId,
            value.BudgetVersion,
            value.Bac,
            value.ActualPercent,
            value.AccruedCost,
            value.Value,
            value.ProgressRecordId,
            value.ProgressVersion,
            clock.UtcNow,
            actorId == Guid.Empty ? null : actorId);

        db.EarnedValueSnapshots.Add(snapshot);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // A concurrent request stored the same calculation first; the unique index keeps one row.
            db.Entry(snapshot).State = EntityState.Detached;
            var winner = await FindSnapshotAsync(query, cancellationToken).ConfigureAwait(false);

            if (winner is null)
            {
                throw;
            }

            return Result.Success(ToDto(winner, includeAmounts: true));
        }

        return Result.Success(ToDto(snapshot, includeAmounts: true));
    }

    /// <summary>
    /// One stored calculation by id. Forced RLS makes another tenant's row invisible, so a foreign id
    /// and an unknown id are both 404 and never leak existence.
    /// </summary>
    public async Task<Result<EarnedValueSnapshotDto>> GetSnapshotAsync(
        Guid id,
        bool includeAmounts,
        CancellationToken cancellationToken = default)
    {
        var snapshot = id == Guid.Empty
            ? null
            : await db.EarnedValueSnapshots.AsNoTracking()
                .FirstOrDefaultAsync(row => row.Id == id, cancellationToken)
                .ConfigureAwait(false);

        return snapshot is null
            ? Result.Failure<EarnedValueSnapshotDto>(Error.NotFound(
                CostErrorCodes.EarnedValueSnapshotNotFound,
                "cost.error.earned_value_snapshot_not_found"))
            : Result.Success(ToDto(snapshot, includeAmounts));
    }

    public async Task<Result<IReadOnlyList<EarnedValueSnapshotDto>>> ListSnapshotsAsync(
        Guid projectId,
        Guid? workPackageId,
        bool includeAmounts,
        CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty)
        {
            return Result.Failure<IReadOnlyList<EarnedValueSnapshotDto>>(Error.Validation(
                CostErrorCodes.LedgerProjectRequired, "cost.error.ledger_project_required"));
        }

        var rows = db.EarnedValueSnapshots.AsNoTracking().Where(s => s.ProjectId == projectId);

        if (workPackageId is { } filter)
        {
            rows = rows.Where(s => s.WorkPackageId == filter);
        }

        var snapshots = await rows
            .OrderByDescending(s => s.StatusDate)
            .ThenByDescending(s => s.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<EarnedValueSnapshotDto>>(
            snapshots.Select(s => ToDto(s, includeAmounts)).ToList());
    }

    /// <summary>
    /// Month-end points from the first status date to <paramref name="to"/>, capped so a wide range
    /// cannot turn one request into thousands of calculations.
    /// </summary>
    private static List<DateOnly> CurveDates(DateOnly from, DateOnly to)
    {
        var dates = new List<DateOnly> { from };
        var cursor = from;

        while (dates.Count < MaxCurvePoints)
        {
            var monthEnd = new DateOnly(cursor.Year, cursor.Month, DateTime.DaysInMonth(cursor.Year, cursor.Month));

            if (monthEnd >= to)
            {
                break;
            }

            if (monthEnd > cursor)
            {
                dates.Add(monthEnd);
            }

            cursor = new DateOnly(cursor.Year, cursor.Month, 1).AddMonths(1);
        }

        if (dates[^1] != to)
        {
            dates.Add(to);
        }

        return dates;
    }

    private async Task<Result<Computation>> ComputeAsync(
        EarnedValueQuery query,
        CancellationToken cancellationToken)
    {
        if (query.ProjectId == Guid.Empty)
        {
            return Result.Failure<Computation>(Error.Validation(
                CostErrorCodes.LedgerProjectRequired, "cost.error.ledger_project_required"));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<Computation>(Error.Validation(
                CostErrorCodes.LedgerTenantRequired, "cost.error.ledger_tenant_required"));
        }

        var budget = await db.Budgets.AsNoTracking()
            .Include(b => b.Lines)
            .SingleOrDefaultAsync(
                b => b.ProjectId == query.ProjectId
                     && b.IsCurrent
                     && b.Status == BudgetStatus.Approved,
                cancellationToken)
            .ConfigureAwait(false);

        if (budget is null)
        {
            return Result.Failure<Computation>(Error.Validation(
                CostErrorCodes.EarnedValueBacUnavailable, "cost.error.earned_value_bac_unavailable"));
        }

        var lines = query.WorkPackageId is { } workPackageId
            ? budget.Lines.Where(line => line.WorkPackageId == workPackageId).ToList()
            : budget.Lines.ToList();

        var bac = lines.Sum(line => line.TotalAmount);

        var progressRows = await db.VerifiedProgressPoints.AsNoTracking()
            .Where(point => point.ProjectId == query.ProjectId && point.AsOfDate <= query.StatusDate)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (query.WorkPackageId is { } filter)
        {
            progressRows = progressRows.Where(point => point.WorkPackageId == filter).ToList();
        }

        var latestByWorkPackage = progressRows
            .GroupBy(point => point.WorkPackageId)
            .Select(group => group
                .OrderByDescending(point => point.AsOfDate)
                .ThenByDescending(point => point.OccurredAt)
                .ThenByDescending(point => point.Version)
                .ThenByDescending(point => point.Id)
                .First())
            .ToDictionary(point => point.WorkPackageId);

        var earnedValue = 0m;

        foreach (var group in lines.GroupBy(line => line.WorkPackageId))
        {
            if (latestByWorkPackage.TryGetValue(group.Key, out var point))
            {
                earnedValue += group.Sum(line => line.TotalAmount) * point.Percentage / 100m;
            }
        }

        earnedValue = decimal.Round(earnedValue, 4, MidpointRounding.AwayFromZero);

        var actualPercent = bac == 0m
            ? 0m
            : decimal.Round(earnedValue / bac * 100m, 8, MidpointRounding.AwayFromZero);

        var accruedQuery = db.Entries.AsNoTracking().Where(entry =>
            entry.ProjectId == query.ProjectId
            && entry.Measure == CostMeasure.Accrued
            && entry.PostingDate <= query.StatusDate);

        if (query.WorkPackageId is { } accruedFilter)
        {
            accruedQuery = accruedQuery.Where(entry => entry.WorkPackageId == accruedFilter);
        }

        var accruedCost = await accruedQuery
            .Select(entry => (decimal?)entry.AmountBase)
            .SumAsync(cancellationToken)
            .ConfigureAwait(false) ?? 0m;

        var plannedPercent = await PlannedPercentAsync(query, lines, bac, cancellationToken).ConfigureAwait(false);
        var value = EarnedValueProjection.Calculate(bac, plannedPercent, actualPercent, accruedCost);
        var currency = await baseCurrency.GetAsync(cancellationToken).ConfigureAwait(false) ?? budget.Currency;
        // A snapshot names the progress record it used only when exactly one verified point
        // contributed; a project-level figure that summed several points names none, rather than
        // pretending one of them is the source.
        var single = latestByWorkPackage.Count == 1 ? latestByWorkPackage.Values.First() : null;

        return Result.Success(new Computation(
            budget.Id,
            budget.Version,
            currency,
            bac,
            actualPercent,
            accruedCost,
            single?.ProgressRecordId,
            single?.Version,
            value));
    }

    /// <summary>
    /// Budget-weighted planned percent from the current baseline curve (BR-CST-31). Null when any
    /// budgeted work package has no curve: a partial plan would understate PV.
    /// </summary>
    private async Task<decimal?> PlannedPercentAsync(
        EarnedValueQuery query,
        List<CostBudgetLine> lines,
        decimal bac,
        CancellationToken cancellationToken)
    {
        if (bac == 0m)
        {
            return null;
        }

        var curves = (await db.PlannedCurvePoints.AsNoTracking()
                .Where(point => point.ProjectId == query.ProjectId && point.IsCurrent)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToLookup(point => point.WorkPackageId);

        var planned = 0m;
        foreach (var group in lines.GroupBy(line => line.WorkPackageId))
        {
            if (WpPlannedCurvePoint.At(curves[group.Key], query.StatusDate) is not { } percent)
            {
                return null;
            }

            planned += group.Sum(line => line.TotalAmount) * percent;
        }

        return decimal.Round(planned / bac, 8, MidpointRounding.AwayFromZero);
    }

    private Task<EarnedValueSnapshot?> FindSnapshotAsync(
        EarnedValueQuery query,
        CancellationToken cancellationToken) =>
        db.EarnedValueSnapshots.AsNoTracking().FirstOrDefaultAsync(
            snapshot => snapshot.ProjectId == query.ProjectId
                        && snapshot.WorkPackageId == query.WorkPackageId
                        && snapshot.StatusDate == query.StatusDate
                        && snapshot.FormulaVersion == EarnedValueProjection.FormulaVersion,
            cancellationToken);

    private static EarnedValueView ToView(
        EarnedValueQuery query,
        Computation computation,
        bool includeAmounts)
    {
        var value = computation.Value;

        return new EarnedValueView(
            query.ProjectId,
            query.WorkPackageId,
            query.StatusDate,
            value.FormulaVersion,
            computation.BudgetId,
            computation.BudgetVersion,
            computation.Currency,
            includeAmounts ? computation.Bac : null,
            value.PlannedPercent,
            computation.ActualPercent,
            includeAmounts ? computation.AccruedCost : null,
            includeAmounts ? value.Pv : null,
            includeAmounts ? value.Ev : null,
            includeAmounts ? value.Cv : null,
            includeAmounts ? value.Sv : null,
            includeAmounts ? value.Cpi : null,
            includeAmounts ? value.Spi : null,
            value.MissingInputs);
    }

    private static EarnedValueSnapshotDto ToDto(EarnedValueSnapshot snapshot, bool includeAmounts) =>
        new(
            snapshot.Id,
            snapshot.ProjectId,
            snapshot.WorkPackageId,
            snapshot.StatusDate,
            snapshot.FormulaVersion,
            snapshot.BudgetId,
            snapshot.BudgetVersion,
            snapshot.BaselineId,
            snapshot.BaselineVersion,
            includeAmounts ? snapshot.Bac : null,
            includeAmounts ? snapshot.PlannedPercent : null,
            snapshot.ProgressRecordId,
            snapshot.ProgressVersion,
            snapshot.ActualPercent,
            includeAmounts ? snapshot.AccruedCost : null,
            includeAmounts ? snapshot.Pv : null,
            includeAmounts ? snapshot.Ev : null,
            includeAmounts ? snapshot.Cv : null,
            includeAmounts ? snapshot.Sv : null,
            includeAmounts ? snapshot.Cpi : null,
            includeAmounts ? snapshot.Spi : null,
            snapshot.CreatedAt);

    private sealed record Computation(
        Guid BudgetId,
        int BudgetVersion,
        string Currency,
        decimal Bac,
        decimal ActualPercent,
        decimal AccruedCost,
        Guid? ProgressRecordId,
        int? ProgressVersion,
        ProjectedEarnedValue Value);
}
