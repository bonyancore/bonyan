using Construction.Kernel;
using Construction.Procurement.Core.Domain.SupplierInvoices;

namespace Construction.Procurement.Core.Domain.Payments;

/// <summary>
/// Turns a requested cash amount into an allocation, and applies it to the posted invoice.
/// The split keeps VAT out of the cost measure: the paid amount excluding VAT is the same share of the
/// cash as the invoice subtotal is of its total. The invoice refuses any amount above its unpaid
/// balance, so the allocator cannot overspend an invoice.
/// </summary>
public static class PaymentAllocator
{
    public static decimal Outstanding(SupplierInvoice invoice, decimal scheduledAmount = 0m)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentOutOfRangeException.ThrowIfNegative(scheduledAmount);
        return Math.Max(0m, Math.Round(invoice.TotalAmount - invoice.AmountPaid - scheduledAmount, 4,
            MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Allocates cash against the invoice's net payable. <paramref name="scheduledAmount"/> includes
    /// other open payment allocations; <paramref name="priorPaidExVatAmount"/> includes paid and
    /// still-open allocations so the final one can absorb rounding residue.
    /// </summary>
    public static PaymentAllocationInput Allocate(
        SupplierInvoice invoice,
        decimal cashAmount,
        decimal scheduledAmount = 0m,
        decimal priorPaidExVatAmount = 0m)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        if (invoice.Status is not (SupplierInvoiceStatus.Approved or SupplierInvoiceStatus.Posted))
        {
            throw new DomainRuleViolation(
                "procurement.payment_invoice_not_approved",
                $"Invoice '{invoice.Id}' is {invoice.Status}; only an approved invoice can be paid.");
        }
        ArgumentOutOfRangeException.ThrowIfNegative(scheduledAmount);
        ArgumentOutOfRangeException.ThrowIfNegative(priorPaidExVatAmount);

        cashAmount = Math.Round(cashAmount, 4, MidpointRounding.AwayFromZero);
        if (cashAmount <= 0m)
        {
            throw new DomainRuleViolation(
                "procurement.payment_allocation_invalid", "A payment allocation must be positive.");
        }

        var outstanding = Outstanding(invoice, scheduledAmount);
        if (cashAmount > outstanding)
        {
            throw new DomainRuleViolation(
                "procurement.payment_exceeds_invoice_balance",
                $"Invoice '{invoice.Id}' has {outstanding:0.####} unpaid; {cashAmount:0.####} was requested.");
        }

        if (invoice.TotalAmount <= 0m)
            throw new DomainRuleViolation(
                "procurement.payment_invoice_not_payable", "An invoice with no positive payable balance cannot be paid.");

        var settledFraction = Math.Round(cashAmount / invoice.TotalAmount, 12, MidpointRounding.AwayFromZero);
        var isFinalAllocation = invoice.AmountPaid + scheduledAmount + cashAmount >= invoice.TotalAmount;
        var paidExVat = isFinalAllocation
            ? Math.Round(invoice.SubtotalAmount - priorPaidExVatAmount, 4, MidpointRounding.AwayFromZero)
            : Math.Round(invoice.SubtotalAmount * settledFraction, 4, MidpointRounding.AwayFromZero);
        if (paidExVat < 0m)
            throw new DomainRuleViolation(
                "procurement.payment_ex_vat_overallocated", "Paid ex-VAT allocations exceed the invoice subtotal.");

        return new PaymentAllocationInput(invoice.Id, cashAmount, paidExVat, settledFraction);
    }

    /// <summary>Records the allocation on the invoice. The caller owns the transaction and the commit.</summary>
    public static void Apply(SupplierInvoice invoice, decimal cashAmount, Guid actorId, DateTimeOffset now) =>
        invoice.RecordPayment(cashAmount, actorId, now);

    /// <summary>Reverses a recorded allocation on the invoice.</summary>
    public static void Reverse(SupplierInvoice invoice, decimal cashAmount, Guid actorId, DateTimeOffset now) =>
        invoice.ReversePayment(cashAmount, actorId, now);

}
