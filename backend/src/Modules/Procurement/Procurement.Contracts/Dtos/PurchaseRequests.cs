namespace Construction.Procurement.Contracts;

public sealed record CreatePurchaseRequest(
    Guid ProjectId, string Currency, IReadOnlyList<CreatePurchaseRequestLine> Lines,
    string? Priority = null, string? Notes = null);

public sealed record CreatePurchaseRequestLine(
    Guid WorkPackageId, Guid CostCodeId, Guid? MaterialId, string ItemDescription,
    decimal Quantity, string UnitCode, DateOnly NeededByDate, decimal? EstimatedUnitPrice = null,
    Guid? ZoneId = null);

public sealed record PurchaseRequestDetails(
    Guid Id, string? PrNumber, Guid ProjectId, string Status, Guid? RequestedBy,
    string? Priority, string? Notes, string? Currency, decimal? EstimatedAmount,
    Guid? ApprovalInstanceId, string? BudgetStatus, string? RejectionReason,
    uint RowVersion, IReadOnlyList<PurchaseRequestLineDetails> Lines);

public sealed record PurchaseRequestLineDetails(
    Guid Id, Guid? WorkPackageId, Guid? CostCodeId, Guid? MaterialId, string ItemDescription,
    decimal Quantity, string UnitCode, DateOnly? NeededByDate, decimal? EstimatedUnitPrice,
    Guid? ZoneId);
