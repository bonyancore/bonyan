using Construction.Contracts.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Construction.Contracts.Infrastructure.Tasks;

/// <summary>
/// Record-level source visibility for Contracts records referenced by Platform tasks.
/// A source stays visible only when the record exists in the tenant and the actor can access its project.
/// </summary>
internal sealed class ContractsTaskSourceAccessProvider(
    ContractsDbContext db,
    IProjectVisibilityService projectVisibility) : ITaskSourceAccessProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("contracts.", StringComparison.OrdinalIgnoreCase);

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

        var contractIds = Ids(refs, "contracts.contract");
        if (contractIds.Length > 0)
        {
            var rows = await db.Contracts.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && contractIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ProjectId }).ToListAsync(cancellationToken).ConfigureAwait(false);
            Deny(refs, "contracts.contract", rows.ToDictionary(x => x.Id, x => x.ProjectId), visibility, denied);
        }

        var variationIds = Ids(refs, "contracts.variation");
        if (variationIds.Length > 0)
        {
            var rows = await db.VariationOrders.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && variationIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ProjectId }).ToListAsync(cancellationToken).ConfigureAwait(false);
            Deny(refs, "contracts.variation", rows.ToDictionary(x => x.Id, x => x.ProjectId), visibility, denied);
        }

        var paIds = Ids(refs, "contracts.payment_application");
        if (paIds.Length > 0)
        {
            var rows = await db.PaymentApplications.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && paIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ProjectId }).ToListAsync(cancellationToken).ConfigureAwait(false);
            Deny(refs, "contracts.payment_application", rows.ToDictionary(x => x.Id, x => x.ProjectId), visibility, denied);
        }

        var guaranteeIds = Ids(refs, "contracts.guarantee");
        if (guaranteeIds.Length > 0)
        {
            var rows = await db.Guarantees.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && guaranteeIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ProjectId }).ToListAsync(cancellationToken).ConfigureAwait(false);
            Deny(refs, "contracts.guarantee", rows.ToDictionary(x => x.Id, x => x.ProjectId), visibility, denied);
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
