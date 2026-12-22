using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Tasks;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Procurement.Infrastructure.Tasks;

/// <summary>Read-only source-record labels for Procurement records referenced by Platform tasks.</summary>
internal sealed class ProcurementTaskSourceTitleProvider(ProcurementDbContext db) : ITaskSourceTitleProvider
{
    public bool CanHandle(string entityType) =>
        entityType.StartsWith("procurement.", StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlyDictionary<TaskSourceRef, TaskSourceTitle>> GetAsync(
        Guid tenantId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<TaskSourceRef, TaskSourceTitle>();
        var tenant = new TenantId(tenantId);

        var prIds = Ids(refs, "procurement.purchase_request");
        if (prIds.Length > 0)
        {
            var rows = await db.PurchaseRequests.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && prIds.Contains(x.Id))
                .Select(x => new { x.Id, x.PrNumber }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("procurement.purchase_request", row.Id)] =
                    new TaskSourceTitle(row.PrNumber, row.PrNumber is null ? "Purchase request" : $"Purchase request {row.PrNumber}");
            }
        }

        var poIds = Ids(refs, "procurement.purchase_order");
        if (poIds.Length > 0)
        {
            var rows = await db.PurchaseOrders.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && poIds.Contains(x.Id))
                .Select(x => new { x.Id, x.PoNumber }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("procurement.purchase_order", row.Id)] =
                    new TaskSourceTitle(row.PoNumber, $"Purchase order {row.PoNumber}");
            }
        }

        var rfqIds = Ids(refs, "procurement.rfq");
        if (rfqIds.Length > 0)
        {
            var rows = await db.Rfqs.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && rfqIds.Contains(x.Id))
                .Select(x => new { x.Id, x.RfqNumber, x.Title }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("procurement.rfq", row.Id)] =
                    new TaskSourceTitle(row.RfqNumber, row.Title);
            }
        }

        var grnIds = Ids(refs, "procurement.goods_receipt");
        if (grnIds.Length > 0)
        {
            var rows = await db.GoodsReceipts.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && grnIds.Contains(x.Id))
                .Select(x => new { x.Id, x.GrnNumber }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("procurement.goods_receipt", row.Id)] =
                    new TaskSourceTitle(row.GrnNumber, row.GrnNumber is null ? "Goods receipt" : $"Goods receipt {row.GrnNumber}");
            }
        }

        var rnIds = Ids(refs, "procurement.return_note");
        if (rnIds.Length > 0)
        {
            var rows = await db.ReturnNotes.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && rnIds.Contains(x.Id))
                .Select(x => new { x.Id, x.ReturnNumber }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("procurement.return_note", row.Id)] =
                    new TaskSourceTitle(row.ReturnNumber, row.ReturnNumber is null ? "Return note" : $"Return note {row.ReturnNumber}");
            }
        }

        var siIds = Ids(refs, "procurement.supplier_invoice");
        if (siIds.Length > 0)
        {
            var rows = await db.SupplierInvoices.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && siIds.Contains(x.Id))
                .Select(x => new { x.Id, x.InvoiceNumber, x.SupplierInvoiceNumber }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                var code = row.InvoiceNumber ?? row.SupplierInvoiceNumber;
                result[new TaskSourceRef("procurement.supplier_invoice", row.Id)] =
                    new TaskSourceTitle(code, $"Supplier invoice {row.SupplierInvoiceNumber}");
            }
        }

        var pbIds = Ids(refs, "procurement.payment_batch");
        if (pbIds.Length > 0)
        {
            var rows = await db.PaymentBatches.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenant && pbIds.Contains(x.Id))
                .Select(x => new { x.Id, x.BatchNumber }).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[new TaskSourceRef("procurement.payment_batch", row.Id)] =
                    new TaskSourceTitle(row.BatchNumber, $"Payment batch {row.BatchNumber}");
            }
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
