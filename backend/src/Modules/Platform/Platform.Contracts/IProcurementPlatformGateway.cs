using System.Data.Common;
using Construction.Kernel;

namespace Construction.Platform.Contracts;

/// <summary>
/// The procurement record types Platform raises approvals for (Notion 06 §2) and the tenant number
/// series each document uses. The values are fixed by the specification; a producer must not invent
/// a new one. This list lives in Platform because Platform owns the approval policy and the series.
/// </summary>
public static class ProcurementApprovalRecordTypes
{
    public const string PurchaseRequest = "procurement.purchase_request";
    public const string PurchaseOrder = "procurement.purchase_order";
    public const string PaymentBatch = "procurement.payment_batch";
    public const string GoodsReceipt = "procurement.goods_receipt";
    public const string SupplierInvoice = "procurement.supplier_invoice";
    public const string Rfq = "procurement.rfq";
    public const string Quotation = "procurement.quotation";

    public const string PurchaseOrderSeries = "PO";
    public const string PaymentBatchSeries = "PAY";

    public static IReadOnlyCollection<string> All { get; } =
        [PurchaseRequest, PurchaseOrder, PaymentBatch, GoodsReceipt, SupplierInvoice, Rfq, Quotation];

    public static bool IsKnown(string? recordType) =>
        recordType is not null && All.Contains(recordType, StringComparer.Ordinal);
}

/// <summary>
/// Enlists Platform numbering and approval writes in the procurement document's open, tenant-scoped
/// transaction. The caller owns commit and rollback, so the number or approval instance never exists
/// without the record that uses it.
/// </summary>
public interface IProcurementPlatformGateway
{
    /// <summary>Approval record type of a purchase request (kept for the existing callers).</summary>
    const string RecordType = ProcurementApprovalRecordTypes.PurchaseRequest;

    /// <summary>Approval record type of a purchase order (Notion 06 §2).</summary>
    const string PurchaseOrderRecordType = ProcurementApprovalRecordTypes.PurchaseOrder;

    /// <summary>Approval record type of a payment batch (Notion 06 §2).</summary>
    const string PaymentBatchRecordType = ProcurementApprovalRecordTypes.PaymentBatch;

    Task<string> AllocatePurchaseRequestNumberAsync(
        DbConnection connection, DbTransaction transaction, Guid recordId,
        CancellationToken cancellationToken = default);

    Task<Result<Guid>> RequestPurchaseApprovalAsync(
        DbConnection connection, DbTransaction transaction, Guid actorId, Guid requestId,
        Guid projectId, decimal amount, string currency, CancellationToken cancellationToken = default);

    /// <summary>
    /// Allocates the next number from <paramref name="seriesCode"/> inside the caller's transaction.
    /// <paramref name="recordType"/> is stored on the allocation so a number can be traced to its record.
    /// </summary>
    Task<string> AllocateDocumentNumberAsync(
        DbConnection connection, DbTransaction transaction, string seriesCode, string recordType,
        Guid recordId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an approval instance for <paramref name="recordType"/> inside the caller's transaction.
    /// The approval policy and amount limits stay Platform-owned.
    /// </summary>
    Task<Result<Guid>> RequestDocumentApprovalAsync(
        DbConnection connection, DbTransaction transaction, string recordType, Guid actorId,
        Guid recordId, Guid projectId, decimal amount, string currency,
        CancellationToken cancellationToken = default);
}
