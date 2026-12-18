namespace Construction.Procurement.Contracts.Dtos;

public sealed record CreateSupplierInvoiceRequest(Guid ProjectId, Guid PurchaseOrderId,
    string SupplierInvoiceNumber, DateOnly InvoiceDate, string Currency,
    decimal DeductionAmount, string? Comment, IReadOnlyList<CreateSupplierInvoiceLine> Lines,
    decimal? PrintedGrossAmount = null, decimal WithholdingRatePct = 0m, decimal StampAmount = 0m,
    string? TaxCode = null);

public sealed record CreateSupplierInvoiceLine(Guid PurchaseOrderLineId, int PurchaseOrderLineNo,
    string? Description, decimal Quantity, string UnitCode, decimal UnitPrice, decimal TaxRatePct);

public sealed record UpdateSupplierInvoiceRequest(decimal DeductionAmount, string? Comment,
    IReadOnlyList<CreateSupplierInvoiceLine> Lines, decimal? PrintedGrossAmount = null,
    decimal WithholdingRatePct = 0m, decimal StampAmount = 0m, string? TaxCode = null);

public sealed record DisputeSupplierInvoiceRequest(string Reason);
public sealed record SupplierInvoiceReasonRequest(string Reason);
public sealed record AcceptSupplierInvoiceVarianceRequest(string Note);
public sealed record ResolveSupplierInvoiceDisputeRequest(string Resolution);
public sealed record CreateSupplierInvoiceAdjustmentRequest(string SupplierInvoiceNumber,
    DateOnly InvoiceDate, string? Comment, IReadOnlyList<CreateSupplierInvoiceLine> Lines,
    decimal? PrintedGrossAmount = null, decimal WithholdingRatePct = 0m, decimal StampAmount = 0m,
    string? TaxCode = null);

public sealed record SupplierInvoiceDetails(Guid Id, string? InvoiceNumber, string SupplierInvoiceNumber,
    Guid ProjectId, Guid SupplierId, Guid PurchaseOrderId, Guid? PurchaseOrderVersionId,
    DateOnly InvoiceDate, DateOnly DueDate, string Currency, decimal SubtotalAmount,
    decimal TaxAmount, decimal PrintedGrossAmount, decimal DeductionAmount, decimal TotalAmount, decimal AmountPaid,
    string Status, string? DisputeReason, string? HoldReason, Guid? ApprovalInstanceId, uint RowVersion, IReadOnlyList<SupplierInvoiceLineDetails> Lines);
    string Status, string? DisputeReason, string? HoldReason, uint RowVersion, IReadOnlyList<SupplierInvoiceLineDetails> Lines,
    string DocumentType = "invoice", Guid? OriginalInvoiceId = null, string? TaxCode = null,
    decimal WithholdingRatePct = 0m, decimal WithholdingAmount = 0m, decimal StampAmount = 0m,
    Guid? VarianceAcceptedBy = null, DateTimeOffset? VarianceAcceptedAt = null, string? VarianceAcceptanceNote = null,
    string? DisputeResolutionNote = null, Guid? DisputeResolvedBy = null, DateTimeOffset? DisputeResolvedAt = null);

public sealed record SupplierInvoiceListPage(IReadOnlyList<SupplierInvoiceDetails> Items, int Page, int PageSize, int TotalCount);

public sealed record SupplierInvoiceLineDetails(Guid Id, int LineNo, Guid PurchaseOrderLineId,
    int PurchaseOrderLineNo, string Description, decimal Quantity, string UnitCode, decimal UnitPrice,
    string? OriginalUnitCode, decimal ConversionFactor, decimal TaxRatePct, decimal LineAmount, decimal TaxAmount, string MatchResult,
    decimal MatchableQuantity, decimal QuantityVariance, decimal? PriceVariancePct,
    decimal AmountVariance, decimal AccruedAmountMatched);
