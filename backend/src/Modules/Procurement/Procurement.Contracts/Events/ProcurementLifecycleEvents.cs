using System.Text.Json.Serialization;
using Construction.Messaging;

namespace Construction.Procurement.Contracts.Events;

[EventType(EventTypeName)]
public sealed record GoodsReceiptPostedV1(Guid GoodsReceiptId, string GrnNumber, Guid PurchaseOrderId,
    Guid ProjectId, Guid SupplierId, DateOnly ReceiptDate, decimal AcceptedAmount,
    IReadOnlyList<GoodsReceiptPostedLineV1> Lines)
{
    public const string EventTypeName = "procurement.goods_receipt.posted.v1";
}

public sealed record GoodsReceiptPostedLineV1(int LineNo, Guid PurchaseOrderLineId,
    decimal DeliveredQuantity, decimal AcceptedQuantity, decimal RejectedQuantity, string UnitCode,
    decimal AcceptedUnitPrice, decimal AcceptedAmount);

[EventType(EventTypeName)]
public sealed record GoodsReceiptReversedV1(Guid GoodsReceiptId, string GrnNumber,
    Guid PurchaseOrderId, Guid ProjectId, Guid SupplierId, string Reason,
    IReadOnlyList<GoodsReceiptReversedLineV1> Lines)
{
    public const string EventTypeName = "procurement.goods_receipt.reversed.v1";
}

public sealed record GoodsReceiptReversedLineV1(Guid PurchaseOrderLineId, decimal AcceptedQuantity, decimal AcceptedAmount);

[EventType(EventTypeName)]
public sealed record ReturnNotePostedV1(Guid ReturnNoteId, string ReturnNumber, Guid GoodsReceiptId,
    Guid PurchaseOrderId, Guid ProjectId, Guid SupplierId, DateOnly ReturnDate, string Reason,
    decimal TotalAmount, string Currency, IReadOnlyList<ReturnNotePostedLineV1> Lines)
{
    public const string EventTypeName = "procurement.return_note.posted.v1";
}

public sealed record ReturnNotePostedLineV1(int LineNo, Guid GoodsReceiptLineId, Guid PurchaseOrderLineId,
    decimal Quantity, decimal UnitPrice, decimal Amount);

[EventType(EventTypeName)]
public sealed record ReturnNoteCancelledV1(Guid ReturnNoteId, string ReturnNumber, Guid GoodsReceiptId,
    Guid PurchaseOrderId, Guid ProjectId, Guid SupplierId, string Reason, decimal TotalAmount, string Currency,
    IReadOnlyList<ReturnNotePostedLineV1> Lines)
{
    public const string EventTypeName = "procurement.return_note.cancelled.v1";
}

[EventType(EventTypeName)]
public sealed record SupplierInvoiceRegisteredV1(Guid SupplierInvoiceId, string InvoiceNumber,
    string SupplierInvoiceNumber, Guid ProjectId, Guid SupplierId, Guid PurchaseOrderId,
    decimal TotalAmount, string Currency, string Status)
{
    public const string EventTypeName = "procurement.invoice.registered.v1";
}

[EventType(EventTypeName)]
public sealed record SupplierInvoicePostedV1(Guid SupplierInvoiceId, string InvoiceNumber,
    Guid ProjectId, Guid SupplierId, Guid PurchaseOrderId, decimal TotalAmount,
    string Currency, DateOnly InvoiceDate, DateOnly DueDate)
{
    public const string EventTypeName = "procurement.supplier_invoice.posted.v1";
}

[EventType(EventTypeName)]
public sealed record SupplierInvoiceDisputedV1(Guid SupplierInvoiceId, string? InvoiceNumber,
    string SupplierInvoiceNumber, Guid ProjectId, Guid SupplierId, Guid PurchaseOrderId,
    decimal TotalAmount, string Currency, string Reason)
{
    public const string EventTypeName = "procurement.invoice.disputed.v1";
}

[EventType(EventTypeName)]
public sealed record SupplierInvoiceMatchedV1(Guid SupplierInvoiceId, string? InvoiceNumber,
    string SupplierInvoiceNumber, Guid ProjectId, Guid SupplierId, Guid PurchaseOrderId,
    decimal TotalAmount, string Currency, string Status,
    IReadOnlyList<SupplierInvoiceMatchedLineV1> Lines, bool Reversal = false)
{
    public const string EventTypeName = "procurement.invoice.matched.v1";
}

public sealed record SupplierInvoiceMatchedLineV1(Guid PurchaseOrderLineId, decimal InvoiceQuantity,
    decimal MatchableQuantity, string Result, decimal AmountVariance, decimal AccruedAmountMatched);

[EventType(EventTypeName)]
public sealed record PaymentScheduledV1(Guid BatchId, Guid PaymentId, string PaymentNumber,
    Guid SupplierId, Guid? ProjectId, DateOnly ScheduledDate, decimal Amount, string Currency,
    IReadOnlyList<PaymentScheduledAllocationV1> Allocations) : IIntegrationEvent
{
    public const string EventTypeName = "procurement.payment.scheduled.v1";
    [JsonIgnore] public Guid AggregateId => PaymentId;
}

public sealed record PaymentScheduledAllocationV1(Guid InvoiceId, decimal CashAmount);

[EventType(EventTypeName)]
public sealed record PaymentExecutedV1(Guid PaymentId, string PaymentNumber, DateOnly ExecutedDate,
    string? BankReference, decimal Amount, string Currency,
    IReadOnlyList<PaymentExecutedAllocationV1> Allocations, bool Reversal) : IIntegrationEvent
{
    public const string EventTypeName = "procurement.payment.executed.v1";
    [JsonIgnore] public Guid AggregateId => PaymentId;
}

public sealed record PaymentExecutedAllocationV1(Guid InvoiceId, Guid ProjectId, Guid? WorkPackageId,
    decimal CashAmount, decimal SettledFraction, decimal PaidExVatAmount);
