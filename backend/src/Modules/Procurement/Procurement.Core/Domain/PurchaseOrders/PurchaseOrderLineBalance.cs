using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Procurement.Core.Domain.PurchaseOrders;

/// <summary>
/// Per-line balances of a purchase order (PRC-407). The row starts when the PO is issued and is
/// updated by goods receipts, posted supplier invoices and executed payments.
/// </summary>
public sealed class PurchaseOrderLineBalance : ITenantScopedEntity
{
    private PurchaseOrderLineBalance() { }

    public TenantId TenantId { get; set; }
    public Guid PurchaseOrderId { get; private set; }
    public Guid PurchaseOrderLineId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid SupplierId { get; private set; }
    public Guid PurchaseOrderVersionId { get; private set; }
    public int LineNo { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public decimal OrderedQty { get; private set; }
    public decimal ReceivedQty { get; private set; }
    public decimal InvoicedQty { get; private set; }
    public decimal OrderedAmount { get; private set; }
    public decimal ReceivedAmount { get; private set; }
    public decimal InvoicedAmount { get; private set; }
    public decimal PaidAmount { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public decimal RemainingQty => Math.Max(0m, OrderedQty - ReceivedQty);
    public decimal UninvoicedQty => Math.Max(0m, OrderedQty - InvoicedQty);
    public decimal UnpaidAmount => Math.Max(0m, InvoicedAmount - PaidAmount);

    public static PurchaseOrderLineBalance Create(
        TenantId tenantId,
        Guid projectId,
        Guid supplierId,
        Guid purchaseOrderId,
        Guid purchaseOrderLineId,
        Guid purchaseOrderVersionId,
        int lineNo,
        string currency,
        decimal orderedQty,
        decimal orderedAmount,
        DateTimeOffset now)
    {
        if (tenantId.Value == Guid.Empty || projectId == Guid.Empty || supplierId == Guid.Empty ||
            purchaseOrderId == Guid.Empty || purchaseOrderLineId == Guid.Empty || purchaseOrderVersionId == Guid.Empty)
            throw new DomainRuleViolation("procurement.po_balance_identity_invalid", "Balance identity, project and supplier are required.");
        if (lineNo <= 0 || orderedQty <= 0m || orderedAmount < 0m || string.IsNullOrWhiteSpace(currency))
            throw new DomainRuleViolation("procurement.po_balance_values_invalid", "A balance needs a positive line, quantity, currency and a non-negative amount.");

        return new PurchaseOrderLineBalance
        {
            TenantId = tenantId,
            ProjectId = projectId,
            SupplierId = supplierId,
            PurchaseOrderId = purchaseOrderId,
            PurchaseOrderLineId = purchaseOrderLineId,
            PurchaseOrderVersionId = purchaseOrderVersionId,
            LineNo = lineNo,
            Currency = currency.Trim(),
            OrderedQty = Round(orderedQty),
            OrderedAmount = Round(orderedAmount),
            UpdatedAt = now
        };
    }

    public void Reorder(Guid purchaseOrderLineId, Guid purchaseOrderVersionId, int lineNo, string currency, decimal orderedQty, decimal orderedAmount, DateTimeOffset now)
    {
        if (purchaseOrderLineId == Guid.Empty || purchaseOrderVersionId == Guid.Empty || lineNo <= 0 || orderedQty <= 0m || orderedAmount < 0m || string.IsNullOrWhiteSpace(currency))
            throw new DomainRuleViolation("procurement.po_balance_values_invalid", "A balance needs a positive line, quantity, currency and a non-negative amount.");
        PurchaseOrderLineId = purchaseOrderLineId;
        PurchaseOrderVersionId = purchaseOrderVersionId;
        LineNo = lineNo;
        Currency = currency.Trim();
        OrderedQty = Round(orderedQty);
        OrderedAmount = Round(orderedAmount);
        UpdatedAt = now;
    }

    public void ApplyReceipt(decimal acceptedQtyDelta, decimal amountDelta, DateTimeOffset now)
    {
        var nextQty = ReceivedQty + acceptedQtyDelta;
        var nextAmount = ReceivedAmount + amountDelta;
        if (nextQty < -0.00005m || nextAmount < -0.005m)
            throw new DomainRuleViolation("procurement.po_balance_negative", "A receipt reversal would make the received balance negative.");
        ReceivedQty = Round(Math.Max(0m, nextQty));
        ReceivedAmount = Round(Math.Max(0m, nextAmount));
        UpdatedAt = now;
    }

    public void ApplyInvoice(decimal invoicedQtyDelta, decimal amountDelta, DateTimeOffset now)
    {
        var nextQty = InvoicedQty + invoicedQtyDelta;
        var nextAmount = InvoicedAmount + amountDelta;
        if (nextQty < -0.00005m || nextAmount < -0.005m)
            throw new DomainRuleViolation("procurement.po_balance_negative", "An invoice reversal would make the invoiced balance negative.");
        InvoicedQty = Round(Math.Max(0m, nextQty));
        InvoicedAmount = Round(Math.Max(0m, nextAmount));
        UpdatedAt = now;
    }

    public bool HasActivity => ReceivedQty > 0m || InvoicedQty > 0m || ReceivedAmount > 0m ||
        InvoicedAmount > 0m || PaidAmount > 0m;

    public void ApplyPayment(decimal paidAmountDelta, DateTimeOffset now)
    {
        var next = PaidAmount + paidAmountDelta;
        if (next < -0.005m)
            throw new DomainRuleViolation("procurement.po_balance_negative", "A payment reversal would make the paid balance negative.");
        PaidAmount = Round(Math.Max(0m, next));
        UpdatedAt = now;
    }

    private static decimal Round(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}
