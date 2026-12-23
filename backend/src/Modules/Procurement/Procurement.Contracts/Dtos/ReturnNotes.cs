namespace Construction.Procurement.Contracts.Dtos;

public sealed record CreateReturnNoteRequest(Guid ProjectId, Guid GoodsReceiptId, DateOnly ReturnDate,
    string Reason, string? Comment, IReadOnlyList<CreateReturnNoteLine> Lines);

public sealed record UpdateReturnNoteRequest(DateOnly ReturnDate, string Reason, string? Comment,
    IReadOnlyList<CreateReturnNoteLine> Lines);

public sealed record CreateReturnNoteLine(Guid GoodsReceiptLineId, Guid PurchaseOrderLineId,
    int PurchaseOrderLineNo, decimal Quantity, string UnitCode, decimal UnitPrice, string? Note = null);

public sealed record CancelReturnNoteRequest(string Reason);

public sealed record ReturnNoteDetails(Guid Id, string? ReturnNumber, Guid ProjectId, Guid PurchaseOrderId,
    Guid GoodsReceiptId, Guid SupplierId, string Status, DateOnly ReturnDate, string Reason, string? Comment,
    decimal TotalAmount, string? CancelReason, DateTimeOffset? PostedAt, uint RowVersion,
    IReadOnlyList<ReturnNoteLineDetails> Lines);

public sealed record ReturnNoteLineDetails(Guid Id, int LineNo, Guid GoodsReceiptLineId,
    Guid PurchaseOrderLineId, int PurchaseOrderLineNo, decimal Quantity, string UnitCode,
    decimal UnitPrice, decimal LineAmount, string? Note);

public sealed record ReturnNoteListPage(IReadOnlyList<ReturnNoteDetails> Items, int Page, int PageSize, int TotalCount);
