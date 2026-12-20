using System.Text.Json.Serialization;

namespace Construction.Contracts.Contracts.Dtos;

public sealed record BoqItemDto(
    Guid Id,
    Guid ContractId,
    Guid? ParentId,
    string ItemNo,
    string Kind,
    string? DescriptionAr,
    string? DescriptionEn,
    string? UnitCode,
    decimal OriginalQty,
    decimal CurrentQty,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? OriginalRate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CurrentRate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? OriginalAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CurrentAmount,
    Guid? WorkPackageId,
    Guid? CostCodeId,
    int SortOrder,
    Guid? ImportBatchId,
    uint RowVersion);

public sealed record BoqItemPageDto(
    IReadOnlyList<BoqItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record BoqTreeNodeDto(
    BoqItemDto Item,
    IReadOnlyList<BoqTreeNodeDto> Children);

public sealed record BoqMappingGapsDto(
    IReadOnlyList<BoqItemDto> UnmappedItems,
    IReadOnlyList<Guid> WorkPackagesWithoutBoq);

public sealed record CreateBoqItemRequest(
    string ItemNo,
    string Kind,
    string? DescriptionAr,
    string? DescriptionEn,
    string? UnitCode,
    decimal OriginalQty,
    decimal OriginalRate,
    Guid? ParentId = null,
    Guid? WorkPackageId = null,
    Guid? CostCodeId = null,
    int SortOrder = 0);

public sealed record UpdateBoqItemRequest(
    string? DescriptionAr,
    string? DescriptionEn,
    string? UnitCode,
    decimal OriginalQty,
    decimal OriginalRate,
    Guid? ParentId = null,
    Guid? WorkPackageId = null,
    Guid? CostCodeId = null,
    int SortOrder = 0);

public sealed record BoqImportMappingOverride(
    Guid BoqItemId,
    Guid WorkPackageId);

public sealed record CommitBoqImportRequest(
    bool SkipErrors = false,
    IReadOnlyList<BoqImportMappingOverride>? Mappings = null);

public sealed record BoqImportCommitSummaryDto(
    Guid BatchId,
    string Status,
    int RowsCommitted,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? TotalAmount,
    Guid? ErrorReportFileId);
