using Construction.Cash.Infrastructure.Persistence;
using Construction.Platform.Contracts.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Tasks;

/// <summary>Read-only source-record labels for Cash records referenced by Platform tasks.</summary>
internal sealed class CashTaskSourceTitleProvider(CashDbContext db) : ITaskSourceTitleProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("cash.", StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlyDictionary<TaskSourceRef, TaskSourceTitle>> GetAsync(
        Guid tenantId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<TaskSourceRef, TaskSourceTitle>();

        var receivableIds = Ids(refs, "cash.receivable");
        if (receivableIds.Length > 0)
        {
            var rows = await db.Receivables.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenantId && receivableIds.Contains(x.Id))
                .Select(x => new { x.Id, x.SourceType }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("cash.receivable", row.Id)] =
                    new TaskSourceTitle(row.SourceType, "Receivable");
            }
        }

        var payableIds = Ids(refs, "cash.payable");
        if (payableIds.Length > 0)
        {
            var rows = await db.Payables.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenantId && payableIds.Contains(x.Id))
                .Select(x => new { x.Id, x.SourceType }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("cash.payable", row.Id)] =
                    new TaskSourceTitle(row.SourceType, "Payable");
            }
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
