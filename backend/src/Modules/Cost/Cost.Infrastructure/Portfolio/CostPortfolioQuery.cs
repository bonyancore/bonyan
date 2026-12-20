using Construction.Cost.Contracts.Queries;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Portfolio;

internal sealed class CostPortfolioQuery(CostDbContext db) : ICostPortfolioQuery
{
    public async Task<IReadOnlyList<ProjectCostSummary>> GetPortfolioAsync(
        IReadOnlyCollection<Guid> projectIds,
        DateOnly asOf,
        CancellationToken ct = default)
    {
        if (projectIds.Count == 0)
            return [];

        var idSet = projectIds.ToHashSet();

        var budgetRows = await db.Budgets.AsNoTracking()
            .Where(b => idSet.Contains(b.ProjectId) && b.IsCurrent && b.Status == BudgetStatus.Approved)
            .Select(b => new { b.ProjectId, Total = b.Lines.Sum(l => (decimal?)l.TotalAmount) })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var ledgerRows = await db.Entries.AsNoTracking()
            .Where(e => idSet.Contains(e.ProjectId) && e.PostingDate <= asOf)
            .GroupBy(e => new { e.ProjectId, e.Measure })
            .Select(g => new { g.Key.ProjectId, g.Key.Measure, Amount = g.Sum(x => x.AmountBase) })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var budgets = budgetRows.ToDictionary(x => x.ProjectId, x => x.Total);
        var ledger = ledgerRows
            .GroupBy(x => x.ProjectId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(x => x.Measure, x => x.Amount));

        var result = new List<ProjectCostSummary>();
        foreach (var projectId in idSet)
        {
            var hasBudget = budgets.TryGetValue(projectId, out var budgetTotal);
            var hasLedger = ledger.TryGetValue(projectId, out var measures);
            if (!hasBudget && !hasLedger)
                continue;

            decimal? Measure(CostMeasure measure) =>
                hasLedger && measures!.TryGetValue(measure, out var amount) ? amount : null;

            result.Add(new ProjectCostSummary(
                projectId,
                hasBudget ? budgetTotal : null,
                Measure(CostMeasure.Committed),
                Measure(CostMeasure.Accrued),
                Measure(CostMeasure.Invoiced),
                Measure(CostMeasure.Paid)));
        }

        return result;
    }
}