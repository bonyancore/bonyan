using Construction.Docs.Core.Domain.Documents;
using Construction.Docs.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Construction.Docs.Infrastructure.Tasks;

/// <summary>
/// Record-level source visibility for Documents referenced by Platform tasks.
/// Voided or missing documents and documents outside the actor's projects stay hidden.
/// </summary>
internal sealed class DocsTaskSourceAccessProvider(
    DocsDbContext db,
    IProjectVisibilityService projectVisibility) : ITaskSourceAccessProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("docs.", StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlySet<TaskSourceRef>> GetInaccessibleAsync(
        Guid tenantId,
        Guid actorId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default)
    {
        var denied = new HashSet<TaskSourceRef>();
        if (tenantId == Guid.Empty || actorId == Guid.Empty || refs.Count == 0)
        {
            return denied;
        }

        var ids = refs.Where(r => string.Equals(r.EntityType, "docs.document", StringComparison.OrdinalIgnoreCase))
            .Select(r => r.EntityId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();
        if (ids.Length == 0)
        {
            return denied;
        }

        var tenant = new TenantId(tenantId);
        var visibility = await projectVisibility
            .GetVisibilityAsync(tenantId, actorId, cancellationToken)
            .ConfigureAwait(false);
        var rows = await db.Documents.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.TenantId == tenant && ids.Contains(x.Id))
            .Select(x => new { x.Id, x.ProjectId, x.Status })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var byId = rows.ToDictionary(x => x.Id);

        foreach (var item in refs.Where(r => string.Equals(r.EntityType, "docs.document", StringComparison.OrdinalIgnoreCase)))
        {
            if (!byId.TryGetValue(item.EntityId, out var row)
                || !visibility.CanAccess(row.ProjectId)
                || string.Equals(row.Status, DocumentStatus.Void, StringComparison.OrdinalIgnoreCase))
            {
                denied.Add(item);
            }
        }

        return denied;
    }
}
