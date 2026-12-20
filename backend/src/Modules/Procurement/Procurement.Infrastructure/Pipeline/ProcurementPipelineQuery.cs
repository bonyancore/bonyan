using Construction.Procurement.Contracts;
using Construction.Procurement.Core.Domain.GoodsReceipts;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Procurement.Infrastructure.Pipeline;

internal sealed class ProcurementPipelineQuery(ProcurementDbContext db) : IProcurementPipelineQuery
{
    public async Task<ProcurementPipelineSummary> GetPipelineAsync(Guid projectId, CancellationToken ct = default)
    {
        // Load every non-cancelled purchase order for the project (id + status only).
        var orders = await db.PurchaseOrders.AsNoTracking()
            .Where(x => x.ProjectId == projectId && x.Status != PurchaseOrderStatus.Cancelled)
            .Select(x => new { x.Id, x.Status })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (orders.Count == 0)
            return new ProcurementPipelineSummary(projectId, 0, 0, 0, 0);

        var orderIds = orders.Select(x => x.Id).ToHashSet();

        // POs that have at least one posted (non-cancelled/non-reversed) goods receipt.
        var receivedPoIds = await db.GoodsReceipts.AsNoTracking()
            .Where(x => orderIds.Contains(x.PurchaseOrderId) && x.Status == GoodsReceiptStatus.Posted)
            .Select(x => x.PurchaseOrderId)
            .Distinct()
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var receivedSet = receivedPoIds.ToHashSet();

        // POs that have at least one non-cancelled/non-reversed supplier invoice.
        var invoicedPoIds = await db.SupplierInvoices.AsNoTracking()
            .Where(x => orderIds.Contains(x.PurchaseOrderId)
                && x.Status != SupplierInvoiceStatus.Cancelled
                && x.Status != SupplierInvoiceStatus.Reversed)
            .Select(x => x.PurchaseOrderId)
            .Distinct()
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var invoicedSet = invoicedPoIds.ToHashSet();

        int requested = 0, ordered = 0, delivered = 0, invoiced = 0;
        foreach (var po in orders)
        {
            if (invoicedSet.Contains(po.Id)) { invoiced++; continue; }
            if (receivedSet.Contains(po.Id)) { delivered++; continue; }
            if (po.Status == PurchaseOrderStatus.Draft || po.Status == PurchaseOrderStatus.PendingApproval)
                requested++;
            else
                ordered++;
        }

        return new ProcurementPipelineSummary(projectId, requested, ordered, delivered, invoiced);
    }
}
