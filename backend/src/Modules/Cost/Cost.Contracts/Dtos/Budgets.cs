namespace Construction.Cost.Contracts;

public sealed record BudgetLineDto(
    Guid Id,
    Guid WorkPackageId,
    Guid CostCodeId,
    decimal Material,
    decimal Labour,
    decimal Subcontract,
    decimal Equipment,
    decimal Other,
    decimal TotalAmount,
    decimal? BudgetQty,
    decimal? BudgetUnitRate,
    string? UnitCode,
    string ReferenceStatus);

public sealed record BudgetLineInput(
    Guid WorkPackageId,
    Guid CostCodeId,
    decimal Material,
    decimal Labour,
    decimal Subcontract,
    decimal Equipment,
    decimal Other,
    decimal? BudgetQty = null,
    decimal? BudgetUnitRate = null,
    string? UnitCode = null);

public sealed record BudgetDto(
    Guid Id,
    Guid ProjectId,
    string? Number,
    int Version,
    Guid? SupersedesId,
    string? ChangeReason,
    string Status,
    bool IsCurrent,
    decimal TotalAmount,
    string Currency,
    Guid? ApprovalInstanceId,
    int RowVersion,
    IReadOnlyList<BudgetLineDto> Lines);

public sealed record CreateBudgetRequest(
    Guid ProjectId,
    Guid? SupersedesId = null,
    string? ChangeReason = null);

public sealed record UpdateBudgetRequest(
    string? ChangeReason = null);

public sealed record BulkBudgetLinesRequest(
    IReadOnlyList<BudgetLineInput> Lines,
    string? ChangeReason = null);
