using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Tasks;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Procurement.Infrastructure.Tasks;

/// <summary>
/// Record-level source visibility for Procurement records referenced by Platform tasks.
/// A source stays visible only when the record exists in the tenant and the actor can access its project.
/// </summary>
internal sealed class ProcurementTaskSourceAccessProvider(
    ProcurementDbContext db,
    IProjectVisibilityService projectVisibility) : ITaskSourceAccessProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("procurement.", StringComparison.OrdinalIgnoreCase);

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

        var prIds = Ids(refs, "procurement.purchase_request");
        if (prIds.Length > 0)
        {
            var rows = await db.PurchaseRequests.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && prIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ProjectId }).ToListAsync(cancellationToken).ConfigureAwait(false);
            Deny(refs, "procurement.purchase_request", rows.ToDictionary(x => x.Id, x => x.ProjectId), visibility, denied);
        }

        var poIds = Ids(refs, "procurement.purchase_order");
        if (poIds.Length > 0)
        {
            var rows = await db.PurchaseOrders.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && poIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ProjectId }).ToListAsync(cancellationToken).ConfigureAwait(false);
            Deny(refs, "procurement.purchase_order", rows.ToDictionary(x => x.Id, x => x.ProjectId), visibility, denied);
        }

        var rfqIds = Ids(refs, "procurement.rfq");
        if (rfqIds.Length > 0)
        {
            var rows = await db.Rfqs.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && rfqIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ProjectId }).ToListAsync(cancellationToken).ConfigureAwait(false);
            Deny(refs, "procurement.rfq", rows.ToDictionary(x => x.Id, x => x.ProjectId), visibility, denied);
        }

        var grnIds = Ids(refs, "procurement.goods_receipt");
        if (grnIds.Length > 0)
        {
            var rows = await db.GoodsReceipts.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && grnIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ProjectId }).ToListAsync(cancellationToken).ConfigureAwait(false);
            Deny(refs, "procurement.goods_receipt", rows.ToDictionary(x => x.Id, x => x.ProjectId), visibility, denied);
        }

        var rnIds = Ids(refs, "procurement.return_note");
        if (rnIds.Length > 0)
        {
            var rows = await db.ReturnNotes.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && rnIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ProjectId }).ToListAsync(cancellationToken).ConfigureAwait(false);
            Deny(refs, "procurement.return_note", rows.ToDictionary(x => x.Id, x => x.ProjectId), visibility, denied);
        }

        var siIds = Ids(refs, "procurement.supplier_invoice");
        if (siIds.Length > 0)
        {
            var rows = await db.SupplierInvoices.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && siIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ProjectId }).ToListAsync(cancellationToken).ConfigureAwait(false);
            Deny(refs, "procurement.supplier_invoice", rows.ToDictionary(x => x.Id, x => x.ProjectId), visibility, denied);
        }

        var pbIds = Ids(refs, "procurement.payment_batch");
        if (pbIds.Length > 0)
        {
            var rows = await db.PaymentBatches.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && pbIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ProjectId }).ToListAsync(cancellationToken).ConfigureAwait(false);
            Deny(refs, "procurement.payment_batch", rows.ToDictionary(x => x.Id, x => x.ProjectId), visibility, denied);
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
