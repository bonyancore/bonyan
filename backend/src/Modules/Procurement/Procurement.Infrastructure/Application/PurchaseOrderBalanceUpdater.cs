using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Procurement.Infrastructure.Application;

/// <summary>
/// Keeps <c>procurement.purchase_order_line_balances</c> in step with the PO, receipts, invoices and
/// payments (PRC-407). Rows are keyed by purchase order and line number, so a PO amendment that
/// replaces line ids keeps the received, invoiced and paid history of the same line. The updater
/// never calls SaveChanges; the caller commits the balance rows with the document that changed them.
/// </summary>
internal sealed class PurchaseOrderBalanceUpdater(ProcurementDbContext db)
{
    public async Task<Dictionary<int, PurchaseOrderLineBalance>> SyncOrderedAsync(PurchaseOrder order, DateTimeOffset now, CancellationToken ct)
    {
        var version = order.CurrentVersion;
        var stored = await db.PurchaseOrderLineBalances
            .Where(balance => balance.PurchaseOrderId == order.Id)
            .ToListAsync(ct).ConfigureAwait(false);

        // Include rows added or changed earlier in the same unit of work (no SaveChanges yet).
        foreach (var local in db.PurchaseOrderLineBalances.Local)
        {
            if (local.PurchaseOrderId != order.Id)
                continue;
            if (db.Entry(local).State == EntityState.Deleted)
                stored.Remove(local);
            else if (!stored.Any(balance => balance.LineNo == local.LineNo))
                stored.Add(local);
        }

        var result = new Dictionary<int, PurchaseOrderLineBalance>();
        foreach (var line in version.Lines)
        {
            var balance = stored.FirstOrDefault(item => item.LineNo == line.LineNo);
            if (balance is null)
            {
                balance = PurchaseOrderLineBalance.Create(
                    order.TenantId, order.ProjectId, order.SupplierId, order.Id, line.Id, version.Id,
                    line.LineNo, version.Currency, line.Quantity, line.LineAmount, now);
                db.PurchaseOrderLineBalances.Add(balance);
            }
            else
            {
                balance.Reorder(line.Id, version.Id, line.LineNo, version.Currency, line.Quantity, line.LineAmount, now);
            }

            result[line.LineNo] = balance;
        }

        // A line removed by an amendment leaves no balance when nothing happened against it.
        foreach (var balance in stored)
        {
            if (result.ContainsKey(balance.LineNo) || balance.HasActivity)
                continue;
            db.PurchaseOrderLineBalances.Remove(balance);
        }

        return result;
    }

    public async Task ApplyReceiptAsync(
        PurchaseOrder order,
        IReadOnlyDictionary<Guid, decimal> acceptedQtyDeltas,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var balances = await SyncOrderedAsync(order, now, ct).ConfigureAwait(false);
        var lineIds = acceptedQtyDeltas.Keys.ToArray();
        var lineNos = await db.PurchaseOrderLines
            .Where(line => lineIds.Contains(line.Id))
            .Select(line => new { line.Id, line.LineNo })
            .ToDictionaryAsync(line => line.Id, line => line.LineNo, ct).ConfigureAwait(false);

        foreach (var (lineId, qtyDelta) in acceptedQtyDeltas)
        {
            if (qtyDelta == 0m || !lineNos.TryGetValue(lineId, out var lineNo) ||
                !balances.TryGetValue(lineNo, out var balance))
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
        var balances = await SyncOrderedAsync(order, now, ct).ConfigureAwait(false);

        foreach (var group in invoice.Lines.GroupBy(line => line.PurchaseOrderLineNo))
        {
            if (!balances.TryGetValue(group.Key, out var balance))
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

        var balances = await SyncOrderedAsync(order, now, ct).ConfigureAwait(false);

        var groups = invoice.Lines.GroupBy(line => line.PurchaseOrderLineNo)
            .Select(group => new { LineNo = group.Key, Amount = group.Sum(line => line.LineAmount) })
            .Where(group => group.Amount > 0m)
            .ToArray();
        var total = groups.Sum(group => group.Amount);
        if (groups.Length == 0 || total <= 0m)
            return;

        var allocated = 0m;
        for (var index = 0; index < groups.Length; index++)
        {
            var group = groups[index];
            if (!balances.TryGetValue(group.LineNo, out var balance))
                continue;

            var share = index == groups.Length - 1
                ? cashDelta - allocated
                : Math.Round(cashDelta * group.Amount / total, 4, MidpointRounding.AwayFromZero);
            allocated += share;
            balance.ApplyPayment(share, now);
        }
    }
}
