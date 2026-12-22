using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Tasks;
using Construction.Planning.Contracts;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Planning.Infrastructure.Tasks;

/// <summary>
/// Record-level source visibility for Planning site requests. Like the site-request read endpoint,
/// a request that the actor did not create needs <c>planning.site_request.view_all</c> on the project.
/// </summary>
internal sealed class PlanningTaskSourceAccessProvider(
    PlanningDbContext db,
    IProjectVisibilityService projectVisibility,
    IProjectContext projects) : ITaskSourceAccessProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("planning.", StringComparison.OrdinalIgnoreCase);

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

        var tenant = new TenantId(tenantId);
        var visibility = await projectVisibility
            .GetVisibilityAsync(tenantId, actorId, cancellationToken)
            .ConfigureAwait(false);

        var ids = Ids(refs, "planning.site_request");
        if (ids.Length == 0)
        {
            return denied;
        }

        var rows = await db.SiteRequests.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.TenantId == tenant && ids.Contains(x.Id))
            .Select(x => new { x.Id, x.ProjectId, x.RequestedBy })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var byId = rows.ToDictionary(x => x.Id);

        foreach (var item in refs.Where(r => string.Equals(r.EntityType, "planning.site_request", StringComparison.OrdinalIgnoreCase)))
        {
            if (!byId.TryGetValue(item.EntityId, out var row) || !visibility.CanAccess(row.ProjectId))
            {
                denied.Add(item);
                continue;
            }

            if (row.RequestedBy != actorId)
            {
                var supervisor = await projects
                    .EnsureAccessAsync(row.ProjectId, false, PlanningPermissions.SiteRequestViewAll, cancellationToken)
                    .ConfigureAwait(false);
                if (supervisor.IsFailure)
                {
                    denied.Add(item);
                }
            }
        }

        return denied;
    }

    private static Guid[] Ids(IReadOnlyCollection<TaskSourceRef> refs, string entityType) =>
        refs.Where(r => string.Equals(r.EntityType, entityType, StringComparison.OrdinalIgnoreCase))
            .Select(r => r.EntityId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();
}
