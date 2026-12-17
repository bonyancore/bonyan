namespace Construction.Core.Contracts.Dtos;

public sealed record CreateWorkPackageRequest(
    Guid ProjectId, Guid TradeId, string NameAr, string NameEn,
    string ProgressMethod, bool IsTimeRelated,
    Guid? ZoneId = null, Guid? ParentId = null,
    string? DefaultUnitCode = null, Guid? ResponsibleUserId = null);

public sealed record WorkPackageSummary(
    Guid Id, Guid ProjectId, Guid TradeId, Guid? ZoneId, Guid? ParentId,
    string Code, string NameAr, string NameEn, string Status,
    string ProgressMethod, bool IsTimeRelated, uint RowVersion);

public sealed record WorkPackageStateActionRequest(string? Reason = null);

public sealed record UpdateWorkPackageRequest(
    string? NameAr = null, string? NameEn = null,
    string? DefaultUnitCode = null, Guid? ResponsibleUserId = null,
    string? ProgressMethod = null, bool? IsTimeRelated = null,
    int? SortOrder = null);

public sealed record BulkCreateWorkPackagesRequest(IReadOnlyList<CreateWorkPackageRequest> Items);

/// <summary>Outcome of one bulk item; <c>Index</c> is its position in the request.</summary>
public sealed record BulkWorkPackageResult(
    int Index, WorkPackageSummary? Item, string? ErrorCode, string? ErrorMessage);

public sealed record BulkWorkPackagesResponse(IReadOnlyList<BulkWorkPackageResult> Results);

public sealed record SetWorkPackageCostCodesRequest(
    IReadOnlyList<Guid> CostCodeIds, Guid? DefaultCostCodeId = null);

public sealed record WorkPackageCostCodesResponse(
    Guid WorkPackageId, IReadOnlyList<Guid> CostCodeIds, Guid? DefaultCostCodeId);

/// <summary>One page of a keyset-paged list. <c>NextCursor</c> is null on the last page.</summary>
public sealed record WorkPackagePage(IReadOnlyList<WorkPackageSummary> Items, string? NextCursor);
