namespace Construction.Cost.Contracts;

/// <summary>
/// One budget line. The money fields are nullable on purpose: a caller without
/// <c>cost.budget.view_amounts</c> receives them as <c>null</c> and the property is omitted from the
/// JSON, so the amount never leaves the server (CST-201 field-level visibility).
/// </summary>
public sealed record BudgetLineDto(
    Guid Id,
    Guid WorkPackageId,
    Guid CostCodeId,
    decimal? Material,
    decimal? Labour,
    decimal? Subcontract,
    decimal? Equipment,
    decimal? Other,
    decimal? TotalAmount,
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

/// <summary>
/// A budget version. <see cref="TotalAmount"/> is null when the caller may not see amounts; the
/// property is then omitted rather than sent as zero, so a hidden amount can never be mistaken for
/// a real one.
/// </summary>
public sealed record BudgetDto(
    Guid Id,
    Guid ProjectId,
    string? Number,
    int Version,
    Guid? SupersedesId,
    string? ChangeReason,
    string Status,
    bool IsCurrent,
    decimal? TotalAmount,
    string Currency,
    Guid? ApprovalInstanceId,
    int RowVersion,
    IReadOnlyList<BudgetLineDto> Lines);

/// <summary>A budget version in the project list. Amounts are null when the caller may not see them.</summary>
public sealed record BudgetSummaryDto(
    Guid Id,
    Guid ProjectId,
    string? Number,
    int Version,
    Guid? SupersedesId,
    string? ChangeReason,
    string Status,
    bool IsCurrent,
    decimal? TotalAmount,
    string Currency,
    Guid? ApprovalInstanceId,
    int RowVersion,
    int LineCount,
    DateTime CreatedAt);

public sealed record CreateBudgetRequest(
    Guid ProjectId,
    Guid? SupersedesId = null,
    string? ChangeReason = null);

public sealed record UpdateBudgetRequest(
    string? ChangeReason = null);

public sealed record BulkBudgetLinesRequest(
    IReadOnlyList<BudgetLineInput> Lines,
    string? ChangeReason = null);

public sealed record BudgetCompareLineDto(
    Guid WorkPackageId,
    Guid CostCodeId,
    decimal? BaseTotal,
    decimal? OtherTotal,
    decimal? Delta,
    decimal? DeltaPercent,
    string ChangeType);

public sealed record BudgetCompareResultDto(
    Guid BaseBudgetId,
    Guid OtherBudgetId,
    decimal? TotalDelta,
    decimal? TotalDeltaPercent,
    IReadOnlyList<BudgetCompareLineDto> Lines);

public sealed record BudgetTransferLineDto(
    Guid Id,
    Guid BudgetLineId,
    decimal DeltaAmount);

public sealed record BudgetTransferDto(
    Guid Id,
    Guid BudgetId,
    Guid ProjectId,
    string Reason,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    IReadOnlyList<BudgetTransferLineDto> Lines);

public sealed record BudgetTransferLineInput(
    Guid BudgetLineId,
    decimal DeltaAmount);

public sealed record CreateBudgetTransferRequest(
    IReadOnlyList<BudgetTransferLineInput> Lines,
    string Reason);
