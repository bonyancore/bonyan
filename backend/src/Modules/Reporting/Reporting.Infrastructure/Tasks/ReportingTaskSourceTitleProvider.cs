using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Tasks;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Reporting.Infrastructure.Tasks;

/// <summary>Read-only source-record labels for Reporting exceptions referenced by Platform tasks.</summary>
internal sealed class ReportingTaskSourceTitleProvider(ReportingDbContext db) : ITaskSourceTitleProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("reporting.", StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlyDictionary<TaskSourceRef, TaskSourceTitle>> GetAsync(
        Guid tenantId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<TaskSourceRef, TaskSourceTitle>();
        var ids = Ids(refs, "reporting.exception");
        if (ids.Length == 0)
        {
            return result;
        }

        var tenant = new TenantId(tenantId);
        var rows = await db.Exceptions.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.TenantId == tenant && ids.Contains(x.Id))
            .Select(x => new { x.Id, x.RuleCode, x.Category }).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var row in rows)
        {
            result[new TaskSourceRef("reporting.exception", row.Id)] =
                new TaskSourceTitle(row.RuleCode, $"{row.RuleCode} — {row.Category}");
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
