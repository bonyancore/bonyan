using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Procurement.Infrastructure.Application;

/// <summary>
/// Keeps <c>procurement.purchase_order_line_balances</c> in step with the PO, receipts, invoices and
/// payments. Callers own the transaction and the SaveChanges, so balance rows commit with the
/// document that changed them (PRC-407).
/// </summary>
internal sealed class PurchaseOrderBalanceUpdater(ProcurementDbContext db)
{
    public async Task SyncOrderedAsync(PurchaseOrder order, DateTimeOffset now, CancellationToken ct)
    {
        var version = order.CurrentVersion;
        var lineIds = version.Lines.Select(line => line.Id).ToArray();
        var existing = await db.PurchaseOrderLineBalances
            .Where(balance => balance.PurchaseOrderId == order.Id && lineIds.Contains(balance.PurchaseOrderLineId))
            .ToListAsync(ct).ConfigureAwait(false);
        var byLine = existing.ToDictionary(balance => balance.PurchaseOrderLineId);

        foreach (var line in version.Lines)
        {
            if (byLine.TryGetValue(line.Id, out var balance))
            {
                balance.Reorder(version.Id, line.LineNo, version.Currency, line.Quantity, line.LineAmount, now);
                continue;
            }

            db.PurchaseOrderLineBalances.Add(PurchaseOrderLineBalance.Create(
                order.TenantId, order.ProjectId, order.SupplierId, order.Id, line.Id, version.Id,
                line.LineNo, version.Currency, line.Quantity, line.LineAmount, now));
        }
    }

    public async Task ApplyReceiptAsync(
        PurchaseOrder order,
        IReadOnlyDictionary<Guid, decimal> acceptedQtyDeltas,
        DateTimeOffset now,
        CancellationToken ct)
    {
        await SyncOrderedAsync(order, now, ct).ConfigureAwait(false);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        var lineIds = acceptedQtyDeltas.Keys.ToArray();
        var balances = await db.PurchaseOrderLineBalances
            .Where(balance => balance.PurchaseOrderId == order.Id && lineIds.Contains(balance.PurchaseOrderLineId))
            .ToListAsync(ct).ConfigureAwait(false);
        var byLine = balances.ToDictionary(balance => balance.PurchaseOrderLineId);

        foreach (var (lineId, qtyDelta) in acceptedQtyDeltas)
        {
            if (qtyDelta == 0m || !byLine.TryGetValue(lineId, out var balance))
                continue;

            var amountDelta = balance.OrderedQty > 0m
                ? Math.Round(balance.OrderedAmount * qtyDelta / balance.OrderedQty, 4, MidpointRounding.AwayFromZero)
                : 0m;
            balance.ApplyReceipt(qtyDelta, amountDelta, now);
        }
    }

    public async Task ApplyInvoiceAsync(
        PurchaseOrder order,
        SupplierInvoice invoice,
        decimal sign,
        DateTimeOffset now,
        CancellationToken ct)
    {
        await SyncOrderedAsync(order, now, ct).ConfigureAwait(false);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        var lineIds = invoice.Lines.Select(line => line.PurchaseOrderLineId).Distinct().ToArray();
        var balances = await db.PurchaseOrderLineBalances
            .Where(balance => balance.PurchaseOrderId == order.Id && lineIds.Contains(balance.PurchaseOrderLineId))
            .ToListAsync(ct).ConfigureAwait(false);
        var byLine = balances.ToDictionary(balance => balance.PurchaseOrderLineId);

        foreach (var group in invoice.Lines.GroupBy(line => line.PurchaseOrderLineId))
        {
            if (!byLine.TryGetValue(group.Key, out var balance))
                continue;

            var qty = group.Sum(line => line.Quantity);
            var amount = group.Sum(line => line.LineAmount);
            balance.ApplyInvoice(sign * qty, sign * amount, now);
        }
    }

    public async Task ApplyPaymentAsync(
        PurchaseOrder order,
        SupplierInvoice invoice,
        decimal cashDelta,
        DateTimeOffset now,
        CancellationToken ct)
    {
        if (cashDelta == 0m || invoice.Lines.Count == 0)
            return;

        await SyncOrderedAsync(order, now, ct).ConfigureAwait(false);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        var lineIds = invoice.Lines.Select(line => line.PurchaseOrderLineId).Distinct().ToArray();
        var balances = await db.PurchaseOrderLineBalances
            .Where(balance => balance.PurchaseOrderId == order.Id && lineIds.Contains(balance.PurchaseOrderLineId))
            .ToListAsync(ct).ConfigureAwait(false);
        var byLine = balances.ToDictionary(balance => balance.PurchaseOrderLineId);

        var groups = invoice.Lines.GroupBy(line => line.PurchaseOrderLineId)
            .Select(group => new { LineId = group.Key, Amount = group.Sum(line => line.LineAmount) })
            .Where(group => group.Amount > 0m)
            .ToArray();
        var total = groups.Sum(group => group.Amount);
        if (groups.Length == 0 || total <= 0m)
            return;

        var allocated = 0m;
        for (var index = 0; index < groups.Length; index++)
        {
            var group = groups[index];
            if (!byLine.TryGetValue(group.LineId, out var balance))
                continue;

            var share = index == groups.Length - 1
                ? cashDelta - allocated
                : Math.Round(cashDelta * group.Amount / total, 4, MidpointRounding.AwayFromZero);
            allocated += share;
            balance.ApplyPayment(share, now);
        }
    }
}
