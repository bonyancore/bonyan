using Construction.Cash.Infrastructure.Persistence;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Tasks;

/// <summary>
/// Record-level source visibility for Cash records referenced by Platform tasks.
/// The record stays visible only when it exists in the tenant and the actor can access its project.
/// </summary>
internal sealed class CashTaskSourceAccessProvider(
    CashDbContext db,
    IProjectVisibilityService projectVisibility) : ITaskSourceAccessProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("cash.", StringComparison.OrdinalIgnoreCase);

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

        var visibility = await projectVisibility
            .GetVisibilityAsync(tenantId, actorId, cancellationToken)
            .ConfigureAwait(false);

        var receivableIds = Ids(refs, "cash.receivable");
        if (receivableIds.Length > 0)
        {
            var rows = await db.Receivables.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenantId && receivableIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ProjectId }).ToListAsync(cancellationToken).ConfigureAwait(false);
            Deny(refs, "cash.receivable", rows.ToDictionary(x => x.Id, x => x.ProjectId), visibility, denied);
        }

        var payableIds = Ids(refs, "cash.payable");
        if (payableIds.Length > 0)
        {
            var rows = await db.Payables.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenantId && payableIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ProjectId }).ToListAsync(cancellationToken).ConfigureAwait(false);
            Deny(refs, "cash.payable", rows.ToDictionary(x => x.Id, x => x.ProjectId), visibility, denied);
        }

        return denied;
    }

    private static void Deny(
        IReadOnlyCollection<TaskSourceRef> refs,
        string entityType,
        Dictionary<Guid, Guid> projects,
        ProjectVisibilityScope visibility,
        HashSet<TaskSourceRef> denied)
    {
        foreach (var item in refs.Where(r => string.Equals(r.EntityType, entityType, StringComparison.OrdinalIgnoreCase)))
        {
            if (!projects.TryGetValue(item.EntityId, out var projectId) || !visibility.CanAccess(projectId))
            {
                denied.Add(item);
            }
        }
    }

    private static Guid[] Ids(IReadOnlyCollection<TaskSourceRef> refs, string entityType) =>
        refs.Where(r => string.Equals(r.EntityType, entityType, StringComparison.OrdinalIgnoreCase))
            .Select(r => r.EntityId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();
}
