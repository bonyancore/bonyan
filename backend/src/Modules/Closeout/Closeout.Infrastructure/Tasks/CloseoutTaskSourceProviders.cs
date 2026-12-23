using Construction.Closeout.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Construction.Closeout.Infrastructure.Tasks;

internal sealed class CloseoutTaskSourceTitleProvider(CloseoutDbContext db) : ITaskSourceTitleProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("closeout.", StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlyDictionary<TaskSourceRef, TaskSourceTitle>> GetAsync(
        Guid tenantId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<TaskSourceRef, TaskSourceTitle>();
        var ids = refs
            .Where(r => string.Equals(r.EntityType, "closeout.punch_item", StringComparison.OrdinalIgnoreCase))
            .Select(r => r.EntityId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();
        if (ids.Length == 0)
        {
            return result;
        }

        var tenant = new TenantId(tenantId);
        var rows = await db.PunchItems.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.TenantId == tenant && ids.Contains(x.Id))
            .Select(x => new { x.Id, x.PunchNo, x.Title })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var row in rows)
        {
            result[new TaskSourceRef("closeout.punch_item", row.Id)] = new TaskSourceTitle(row.PunchNo, row.Title);
        }

        return result;
    }
}

internal sealed class CloseoutTaskSourceAccessProvider(
    CloseoutDbContext db,
    IProjectVisibilityService projectVisibility) : ITaskSourceAccessProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("closeout.", StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlySet<TaskSourceRef>> GetInaccessibleAsync(
        Guid tenantId,
        Guid actorId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default)
    {
        var denied = new HashSet<TaskSourceRef>();
        var punchRefs = refs
            .Where(r => string.Equals(r.EntityType, "closeout.punch_item", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (tenantId == Guid.Empty || actorId == Guid.Empty || punchRefs.Length == 0)
        {
            return denied;
        }

        var visibility = await projectVisibility
            .GetVisibilityAsync(tenantId, actorId, cancellationToken)
            .ConfigureAwait(false);
        var ids = punchRefs.Select(r => r.EntityId).Where(id => id != Guid.Empty).Distinct().ToArray();
        var tenant = new TenantId(tenantId);
        var projects = await db.PunchItems.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.TenantId == tenant && ids.Contains(x.Id))
            .Select(x => new { x.Id, x.ProjectId })
            .ToDictionaryAsync(x => x.Id, x => x.ProjectId, cancellationToken)
            .ConfigureAwait(false);

        foreach (var item in punchRefs)
        {
            if (!projects.TryGetValue(item.EntityId, out var projectId) || !visibility.CanAccess(projectId))
            {
                denied.Add(item);
            }
        }

        return denied;
    }
}
