using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Tasks;

/// <summary>Read-only source-record labels for Cost records referenced by Platform tasks.</summary>
internal sealed class CostTaskSourceTitleProvider(CostDbContext db) : ITaskSourceTitleProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("cost.", StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlyDictionary<TaskSourceRef, TaskSourceTitle>> GetAsync(
        Guid tenantId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<TaskSourceRef, TaskSourceTitle>();
        var ids = Ids(refs, "cost.budget");
        if (ids.Length == 0)
        {
            return result;
        }

        var tenant = new TenantId(tenantId);
        var rows = await db.Budgets.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.TenantId == tenant && ids.Contains(x.Id))
            .Select(x => new { x.Id, x.Number, x.Version }).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var row in rows)
        {
            result[new TaskSourceRef("cost.budget", row.Id)] =
                new TaskSourceTitle(row.Number, row.Number is null ? $"Budget v{row.Version}" : $"Budget {row.Number}");
        }

        return result;
    }

    private static Guid[] Ids(IReadOnlyCollection<TaskSourceRef> refs, string entityType) =>
        refs.Where(r => string.Equals(r.EntityType, entityType, StringComparison.OrdinalIgnoreCase))
            .Select(r => r.EntityId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();
}
