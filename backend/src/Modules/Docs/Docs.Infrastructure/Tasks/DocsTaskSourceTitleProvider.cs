using Construction.Docs.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Construction.Docs.Infrastructure.Tasks;

/// <summary>Read-only source-record labels for Documents referenced by Platform tasks.</summary>
internal sealed class DocsTaskSourceTitleProvider(DocsDbContext db) : ITaskSourceTitleProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("docs.", StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlyDictionary<TaskSourceRef, TaskSourceTitle>> GetAsync(
        Guid tenantId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<TaskSourceRef, TaskSourceTitle>();
        var ids = Ids(refs, "docs.document");
        if (ids.Length == 0)
        {
            return result;
        }

        var tenant = new TenantId(tenantId);
        var rows = await db.Documents.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.TenantId == tenant && ids.Contains(x.Id))
            .Select(x => new { x.Id, x.ExternalRef, x.TitleEn, x.TitleAr }).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var row in rows)
        {
            result[new TaskSourceRef("docs.document", row.Id)] =
                new TaskSourceTitle(row.ExternalRef, row.TitleEn ?? row.TitleAr);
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
