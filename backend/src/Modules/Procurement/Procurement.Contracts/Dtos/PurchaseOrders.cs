namespace Construction.Procurement.Contracts;

/// <summary>Request body for a manual purchase-order draft (PRC-408).</summary>
public sealed record CreatePurchaseOrderRequest(
    Guid ProjectId,
    Guid SupplierId,
    string Origin,
    Guid? SourcePurchaseRequestId,
    Guid? SourceRfqId,
    Guid? SourceQuoteId,
    PurchaseOrderVersionRequest Version);

/// <summary>One PO version: header values, money and delivery schedule of every line.</summary>
public sealed record PurchaseOrderVersionRequest(
    DateOnly OrderDate,
    string Currency,
    decimal FxRate,
    decimal HeaderDiscountAmount,
    decimal TransportAmount,
    decimal TransportVatRatePct,
    IReadOnlyList<PurchaseOrderLineRequest> Lines,
    string? PaymentTermsCode = null,
    int CreditDays = 0,
    decimal OtherChargesAmount = 0m);

public sealed record PurchaseOrderLineRequest(
    Guid? PurchaseRequestLineId,
    Guid? QuoteLineId,
    Guid? MaterialId,
    string Description,
    decimal Quantity,
    string UnitCode,
    decimal UnitPrice,
    decimal DiscountPct,
    decimal VatRatePct,
    Guid WorkPackageId,
    Guid CostCodeId,
    DateOnly NeededByDate,
    IReadOnlyList<PurchaseOrderDeliverySlotRequest> Schedule,
    bool ReceiptRequired = true,
    int LeadTimeDays = 0);

public sealed record PurchaseOrderDeliverySlotRequest(DateOnly PlannedDate, decimal PlannedQuantity);

/// <summary>Body of the amendment and cancellation commands.</summary>
public sealed record CreatePurchaseOrderAmendmentRequest(string ChangeReason);

public sealed record CancelPurchaseOrderRequest(string Reason);

public sealed record ShortClosePurchaseOrderRequest(string Reason);

public sealed record PurchaseOrderLineDetails(
    Guid Id,
    int LineNo,
    Guid? PurchaseRequestLineId,
    Guid? QuoteLineId,
    Guid? MaterialId,
    string Description,
    decimal Quantity,
    string UnitCode,
    decimal UnitPrice,
    decimal DiscountPct,
    decimal VatRatePct,
    decimal LineAmount,
    decimal LineVatAmount,
    Guid WorkPackageId,
    Guid CostCodeId,
    DateOnly NeededByDate,
    bool ReceiptRequired,
    int LeadTimeDays,
    IReadOnlyList<PurchaseOrderDeliverySlotDetails> Schedule);

public sealed record PurchaseOrderDeliverySlotDetails(DateOnly PlannedDate, decimal PlannedQuantity);

/// <summary>One version of a PO, including the amounts the ledger and approvals read.</summary>
public sealed record PurchaseOrderVersionDetails(
    Guid Id,
    int VersionNo,
    string Status,
    DateOnly OrderDate,
    string Currency,
    string? PaymentTermsCode,
    int CreditDays,
    decimal FxRate,
    decimal HeaderDiscountAmount,
    decimal TransportAmount,
    decimal TransportVatRatePct,
    decimal SubtotalAmount,
    decimal VatAmount,
    decimal TotalAmount,
    decimal BaseTotalAmount,
    decimal OtherChargesAmount,
    string BudgetDecision,
    string? ChangeReason,
    Guid? ApprovedBy,
    DateTimeOffset? ApprovedAt,
    IReadOnlyList<PurchaseOrderLineDetails> Lines);

public sealed record PurchaseOrderDetails(
    Guid Id,
    string PoNumber,
    Guid ProjectId,
    Guid SupplierId,
    string Origin,
    Guid? SourcePurchaseRequestId,
    Guid? SourceRfqId,
    Guid? SourceQuoteId,
    string Status,
    int CurrentVersionNo,
    int? PendingVersionNo,
    Guid? ApprovalInstanceId,
    DateTimeOffset? IssuedAt,
    Guid? IssuedBy,
    string? CancelReason,
    uint RowVersion,
    IReadOnlyList<PurchaseOrderVersionDetails> Versions);

public sealed record PurchaseOrderListPage(
    IReadOnlyList<PurchaseOrderDetails> Items,
    int Page,
    int PageSize,
    int TotalCount);
