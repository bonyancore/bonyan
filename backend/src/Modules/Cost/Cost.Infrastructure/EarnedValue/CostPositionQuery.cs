using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Contracts.Queries;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Core.Domain.EarnedValue;
using Construction.Cost.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.EarnedValue;

internal sealed class CostPositionQuery(CostDbContext db) : ICostPositionQuery
{
    public async Task<ProjectCostPosition> GetAsync(
        Guid projectId, DateOnly statusDate, CancellationToken cancellationToken = default)
    {
        var budget = await db.Budgets.AsNoTracking().Include(x => x.Lines)
            .SingleOrDefaultAsync(x => x.ProjectId == projectId && x.IsCurrent && x.Status == BudgetStatus.Approved, cancellationToken)
            .ConfigureAwait(false);
        var budgets = budget?.Lines.GroupBy(x => x.WorkPackageId)
            .ToDictionary(x => x.Key, x => x.Sum(line => line.TotalAmount)) ?? [];

        var ledger = await db.Entries.AsNoTracking()
            .Where(x => x.ProjectId == projectId && x.PostingDate <= statusDate)
            .GroupBy(x => new { x.WorkPackageId, x.Measure })
            .Select(x => new { x.Key.WorkPackageId, x.Key.Measure, Amount = x.Sum(entry => entry.AmountBase) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var progress = (await db.VerifiedProgressPoints.AsNoTracking()
                .Where(x => x.ProjectId == projectId && x.AsOfDate <= statusDate)
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(x => x.WorkPackageId)
            .ToDictionary(x => x.Key, x => x
                .OrderByDescending(p => p.AsOfDate)
                .ThenByDescending(p => p.OccurredAt)
                .ThenByDescending(p => p.Version)
                .ThenByDescending(p => p.Id)
                .First().Percentage);

        var curves = (await db.PlannedCurvePoints.AsNoTracking()
                .Where(x => x.ProjectId == projectId && x.IsCurrent)
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(x => x.WorkPackageId);

        var ids = budgets.Keys
            .Union(ledger.Where(x => x.WorkPackageId is not null).Select(x => x.WorkPackageId!.Value))
            .Union(curves.Select(x => x.Key));

        WorkPackageCostPosition[] rows = [.. ids.Select(id =>
        {
            decimal? Measure(CostMeasure measure) =>
                ledger.SingleOrDefault(x => x.WorkPackageId == id && x.Measure == measure)?.Amount;

            decimal? bac = budgets.TryGetValue(id, out var amount) ? amount : null;
            var planned = WpPlannedCurvePoint.At(curves[id], statusDate);
            var accrued = Measure(CostMeasure.Accrued);
            var actual = progress.TryGetValue(id, out var pct) ? pct : 0m;
            var value = bac is decimal b ? EarnedValueProjection.Calculate(b, planned, actual, accrued ?? 0m) : null;

            return new WorkPackageCostPosition(
                id, bac, Measure(CostMeasure.Committed), accrued, Measure(CostMeasure.Invoiced),
                Measure(CostMeasure.Paid), planned, value?.Pv, value?.Ev, value?.Cpi, value?.Spi,
                bac is decimal total && value is not null
                    ? EarnedValueProjection.EstimateAtCompletion(total, value.Ev, accrued ?? 0m) : null);
        })];

        var earned = rows.Where(x => x.Ev is not null).Sum(x => x.Ev!.Value);
        // AC includes entries with no work package: the money was spent on this project all the same.
        var spent = ledger.Where(x => x.Measure == CostMeasure.Accrued).Sum(x => x.Amount);
        var budgeted = rows.Where(x => x.Budget is > 0).ToArray();
        var planned = budgeted.Length > 0 && budgeted.All(x => x.Pv is not null) ? budgeted.Sum(x => x.Pv!.Value) : 0m;

        return new ProjectCostPosition(
            rows,
            budget is null ? null : EarnedValueProjection.CostPerformanceIndex(earned, spent),
            planned == 0m ? null : decimal.Round(earned / planned, 8, MidpointRounding.AwayFromZero),
            EarnedValueProjection.EstimateAtCompletion(budgeted.Sum(x => x.Budget!.Value), earned, spent));
    }
}
