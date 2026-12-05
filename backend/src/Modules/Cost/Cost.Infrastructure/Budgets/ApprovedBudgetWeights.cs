using Construction.Cost.Contracts.Queries;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Budgets;

internal sealed class ApprovedBudgetWeights(CostDbContext db) : IApprovedBudgetWeights
{
    public async Task<IReadOnlyDictionary<Guid, decimal>?> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        var budget = await db.Budgets.AsNoTracking().Include(x => x.Lines)
            .SingleOrDefaultAsync(x => x.ProjectId == projectId && x.IsCurrent && x.Status == BudgetStatus.Approved, ct)
            .ConfigureAwait(false);
        return budget?.Lines.GroupBy(x => x.WorkPackageId)
            .ToDictionary(group => group.Key, group => group.Sum(line => line.TotalAmount));
    }
}
