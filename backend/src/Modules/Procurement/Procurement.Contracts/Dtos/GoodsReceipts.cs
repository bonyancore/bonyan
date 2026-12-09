namespace Construction.Procurement.Contracts.Dtos;

public sealed record CreateGoodsReceiptRequest(Guid ProjectId, Guid PurchaseOrderId, Guid ClientRef,
    DateOnly ReceiptDate, Guid ReceivedBy, Guid? SiteZoneId, DateTimeOffset? DeviceCapturedAt,
    string? DeliveryNoteNo, string? VehicleRef, string? Comment,
    IReadOnlyList<CreateGoodsReceiptLine> Lines, IReadOnlyList<GoodsReceiptAttachmentRequest>? Attachments = null);

public sealed record UpdateGoodsReceiptRequest(DateOnly ReceiptDate, Guid ReceivedBy, string? DeliveryNoteNo,
    string? VehicleRef, string? Comment, IReadOnlyList<CreateGoodsReceiptLine> Lines,
    IReadOnlyList<GoodsReceiptAttachmentRequest>? Attachments = null);

public sealed record CreateGoodsReceiptLine(Guid PurchaseOrderLineId, int PurchaseOrderLineNo,
    decimal DeliveredQty, decimal AcceptedQty, decimal RejectedQty, string UnitCode, string Condition,
    string? RejectionReason = null, string? BatchRef = null, DateOnly? ExpiryDate = null, string? Note = null);

public sealed record GoodsReceiptAttachmentRequest(Guid FileId, int? LineNo, string Kind,
    DateTimeOffset? TakenAt = null, string? GpsJson = null);

public sealed record ReverseGoodsReceiptRequest(string Reason);

public sealed record GoodsReceiptDetails(Guid Id, string? GrnNumber, Guid ClientRef, Guid ProjectId,
    Guid PurchaseOrderId, Guid PurchaseOrderVersionId, Guid SupplierId, string Status, DateOnly ReceiptDate, string? DeliveryNoteNo,
    string? VehicleRef, Guid ReceivedBy, string? ReversalReason, uint RowVersion,
    IReadOnlyList<GoodsReceiptLineDetails> Lines, IReadOnlyList<GoodsReceiptAttachmentDetails> Attachments);

public sealed record GoodsReceiptListPage(IReadOnlyList<GoodsReceiptDetails> Items, int Page, int PageSize, int TotalCount);

public sealed record GoodsReceiptLineDetails(Guid Id, int LineNo, Guid PurchaseOrderLineId,
    int PurchaseOrderLineNo, decimal DeliveredQty, decimal AcceptedQty, decimal RejectedQty,
    string UnitCode, string? OriginalUnitCode, string Condition, string? RejectionReason,
    string ToleranceDecision, string? BatchRef, DateOnly? ExpiryDate, string? Note);

public sealed record GoodsReceiptAttachmentDetails(Guid Id, Guid FileId, Guid? GoodsReceiptLineId,
    string Kind, DateTimeOffset? TakenAt);
