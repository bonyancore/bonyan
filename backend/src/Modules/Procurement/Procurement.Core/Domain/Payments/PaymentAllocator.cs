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
    public static decimal Outstanding(SupplierInvoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        return Math.Round(invoice.TotalAmount - invoice.AmountPaid, 4, MidpointRounding.AwayFromZero);
    }

    public static PaymentAllocationInput Allocate(SupplierInvoice invoice, decimal cashAmount)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        if (invoice.Status != SupplierInvoiceStatus.Posted)
        {
            throw new DomainRuleViolation(
                "procurement.payment_invoice_not_posted",
                $"Invoice '{invoice.Id}' is {invoice.Status}; only a posted invoice can be paid.");
        }

        cashAmount = Math.Round(cashAmount, 4, MidpointRounding.AwayFromZero);
        if (cashAmount <= 0m)
        {
            throw new DomainRuleViolation(
                "procurement.payment_allocation_invalid", "A payment allocation must be positive.");
        }

        var outstanding = Outstanding(invoice);
        if (cashAmount > outstanding)
        {
            throw new DomainRuleViolation(
                "procurement.payment_exceeds_invoice_balance",
                $"Invoice '{invoice.Id}' has {outstanding:0.####} unpaid; {cashAmount:0.####} was requested.");
        }

        var paidExVat = invoice.TotalAmount == 0m
            ? 0m
            : Math.Round(cashAmount * invoice.SubtotalAmount / invoice.TotalAmount, 4, MidpointRounding.AwayFromZero);
        var settledFraction = invoice.TotalAmount == 0m
            ? 0m
            : Math.Round(cashAmount / invoice.TotalAmount, 4, MidpointRounding.AwayFromZero);

        return new PaymentAllocationInput(invoice.Id, cashAmount, paidExVat, settledFraction);
    }

    /// <summary>Records the allocation on the invoice. The caller owns the transaction and the commit.</summary>
    public static void Apply(SupplierInvoice invoice, decimal cashAmount, Guid actorId, DateTimeOffset now) =>
        invoice.RecordPayment(cashAmount, actorId, now);

    /// <summary>Reverses a recorded allocation on the invoice.</summary>
    public static void Reverse(SupplierInvoice invoice, decimal cashAmount, Guid actorId, DateTimeOffset now) =>
        invoice.ReversePayment(cashAmount, actorId, now);

}
