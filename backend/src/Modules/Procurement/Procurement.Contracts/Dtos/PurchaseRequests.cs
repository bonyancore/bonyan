namespace Construction.Procurement.Contracts;

public sealed record CreatePurchaseRequest(
    Guid ProjectId, string Currency, IReadOnlyList<CreatePurchaseRequestLine> Lines,
    string? Priority = null, string? Notes = null);

public sealed record CreatePurchaseRequestLine(
    Guid WorkPackageId, Guid CostCodeId, Guid? MaterialId, string ItemDescription,
    decimal Quantity, string UnitCode, DateOnly NeededByDate, decimal? EstimatedUnitPrice = null,
    Guid? ZoneId = null, string? SourcingRoute = null);

public sealed record PurchaseRequestAttachment(
    Guid Id, string FileName, string? Url, DateTimeOffset UploadedAt, Guid? UploadedBy);

public sealed record PurchaseRequestActivity(
    Guid Id, string Action, DateTimeOffset At, Guid? ActorId, string? Note);

public sealed record PurchaseRequestDetails(
    Guid Id, string? PrNumber, Guid ProjectId, Guid? SiteRequestId, string Status, Guid? RequestedBy,
    string? Priority, string? Notes, string? Currency, decimal? EstimatedAmount,
    Guid? ApprovalInstanceId, string? BudgetStatus, string? RejectionReason,
    uint RowVersion, IReadOnlyList<PurchaseRequestLineDetails> Lines,
    IReadOnlyList<PurchaseRequestAttachment> Attachments = null!,
    IReadOnlyList<PurchaseRequestActivity> Activity = null!);

public sealed record UpdatePurchaseRequest(
    string Currency, IReadOnlyList<CreatePurchaseRequestLine> Lines,
    string? Priority = null, string? Notes = null);

public sealed record CancelPurchaseRequest(string Reason);

public sealed record ClearPurchaseRequestDuplicate(string ReviewNote);

public sealed record PurchaseRequestSummary(
    Guid Id, string? PrNumber, Guid ProjectId, string Status, string? Priority,
    string? Currency, decimal? EstimatedAmount, Guid? ApprovalInstanceId, uint RowVersion,
    Guid? RequestedBy = null, Guid? SiteRequestId = null, DateOnly? NeededByDate = null,
    Guid? WorkPackageId = null, Guid? CostCodeId = null);

public sealed record PurchaseRequestListPage(
    IReadOnlyList<PurchaseRequestSummary> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record PurchaseRequestLineDetails(
    Guid Id, Guid? WorkPackageId, Guid? CostCodeId, Guid? MaterialId, string ItemDescription,
    decimal Quantity, string UnitCode, DateOnly? NeededByDate, decimal? EstimatedUnitPrice,
    Guid? ZoneId, string? SourcingRoute = null);
