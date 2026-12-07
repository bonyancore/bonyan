namespace Construction.Core.Contracts.Dtos;

public sealed record CreateCostCodeRequest(
    string Code,
    string NameAr,
    string NameEn,
    int SortOrder,
    bool IsPostable,
    Guid? ParentId = null,
    string? Category = null,
    Guid? TradeId = null,
    string? DefaultUnitCode = null);

public sealed record UpdateCostCodeRequest(
    string NameAr,
    string NameEn,
    int SortOrder,
    string? Category = null,
    string? DefaultUnitCode = null);

public sealed record MoveCostCodeRequest(Guid? NewParentId);

public sealed record CostCodeSummary(
    Guid Id,
    string Code,
    Guid? ParentId,
    int Level,
    string Path,
    string NameAr,
    string NameEn,
    Guid? TradeId,
    string? Category,
    bool IsPostable,
    string? DefaultUnitCode,
    bool IsActive,
    int SortOrder,
    uint RowVersion,
    string[]? Warnings = null);
