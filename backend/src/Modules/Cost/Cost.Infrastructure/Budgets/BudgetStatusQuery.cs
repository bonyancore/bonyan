using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Contracts.Queries;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Budgets;

internal sealed class BudgetStatusQuery(CostDbContext db) : IBudgetStatusQuery
{
    private const decimal WarningUtilization = 0.9m;

    public async Task<BudgetStatusSnapshot> GetAsync(Guid projectId, Guid workPackageId,
        decimal requestedAmount, string currency, CancellationToken ct = default)
    {
        if (projectId == Guid.Empty || workPackageId == Guid.Empty || requestedAmount <= 0m ||
            string.IsNullOrWhiteSpace(currency))
            return Unknown();

        var budget = await db.Budgets.AsNoTracking().Include(x => x.Lines)
            .SingleOrDefaultAsync(x => x.ProjectId == projectId && x.IsCurrent && x.Status == BudgetStatus.Approved, ct)
            .ConfigureAwait(false);
        if (budget is null || !string.Equals(budget.Currency, currency.Trim(), StringComparison.OrdinalIgnoreCase))
            return Unknown();

        var lines = budget.Lines.Where(x => x.WorkPackageId == workPackageId).ToArray();
        if (lines.Length == 0)
            return Unknown();

        var budgetAmount = lines.Sum(x => x.TotalAmount);
        if (budgetAmount <= 0m)
            return Unknown();

        var measures = await db.Entries.AsNoTracking()
            .Where(x => x.ProjectId == projectId && x.WorkPackageId == workPackageId &&
                        (x.Measure == CostMeasure.Committed || x.Measure == CostMeasure.Accrued))
            .GroupBy(x => x.Measure)
            .Select(g => new { Measure = g.Key, Amount = g.Sum(x => x.AmountBase) })
            .ToListAsync(ct).ConfigureAwait(false);
        var committed = measures.Where(x => x.Measure == CostMeasure.Committed).Sum(x => x.Amount);
        var accrued = measures.Where(x => x.Measure == CostMeasure.Accrued).Sum(x => x.Amount);
        var used = committed + accrued;
        var available = budgetAmount - used;
        var projected = used + requestedAmount;

        var status = projected <= budgetAmount
            ? (projected / budgetAmount >= WarningUtilization ? "warning" : "ok")
            : "over";
        return new BudgetStatusSnapshot(status, budgetAmount, committed, accrued, available);
    }

    private static BudgetStatusSnapshot Unknown() => new("unknown", null, null, null, null);
}
