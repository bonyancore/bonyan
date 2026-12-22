using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Tasks;
using Construction.Reporting.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Reporting.Infrastructure.Tasks;

/// <summary>
/// Record-level source visibility for Reporting exceptions. The exception stays visible only when
/// it exists in the tenant and the actor can access its project.
/// </summary>
internal sealed class ReportingTaskSourceAccessProvider(
    ReportingDbContext db,
    IProjectVisibilityService projectVisibility) : ITaskSourceAccessProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("reporting.", StringComparison.OrdinalIgnoreCase);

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

        var ids = refs.Where(r => string.Equals(r.EntityType, "reporting.exception", StringComparison.OrdinalIgnoreCase))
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
        var rows = await db.Exceptions.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.TenantId == tenant && ids.Contains(x.Id))
            .Select(x => new { x.Id, x.ProjectId })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var byId = rows.ToDictionary(x => x.Id, x => x.ProjectId);

        foreach (var item in refs.Where(r => string.Equals(r.EntityType, "reporting.exception", StringComparison.OrdinalIgnoreCase)))
        {
            if (!byId.TryGetValue(item.EntityId, out var projectId) || !visibility.CanAccess(projectId))
            {
                denied.Add(item);
            }
        }

        return denied;
    }
}
