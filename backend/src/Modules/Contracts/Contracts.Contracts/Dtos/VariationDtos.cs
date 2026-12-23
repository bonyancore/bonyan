using System.Text.Json.Serialization;

namespace Construction.Contracts.Contracts.Dtos;

public sealed record VariationOrderDto(
    Guid Id,
    string VariationNumber,
    Guid ContractId,
    Guid ProjectId,
    string Title,
    string? Description,
    string VariationType,
    string Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? EstimatedAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ApprovedAmount,
    string Currency,
    int? TimeImpactDays,
    Guid? BoqItemId,
    string? ReferenceDoc,
    Guid? SubmittedBy,
    DateTimeOffset? SubmittedAt,
    Guid? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? DecisionReason,
    Guid? CreatedBy,
    DateTime CreatedAt,
    uint RowVersion);

public sealed record VariationOrderListResponse(
    IReadOnlyList<VariationOrderDto> Items,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PendingExposureAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ApprovedTotalAmount);

public sealed record CreateVariationOrderRequest(
    string Title,
    string? Description,
    string VariationType,
    decimal EstimatedAmount,
    int? TimeImpactDays = null,
    Guid? BoqItemId = null,
    string? ReferenceDoc = null);

public sealed record UpdateVariationOrderRequest(
    string? Title = null,
    string? Description = null,
    string? VariationType = null,
    decimal? EstimatedAmount = null,
    int? TimeImpactDays = null,
    Guid? BoqItemId = null,
    string? ReferenceDoc = null);

public sealed record ApproveVariationOrderRequest(
    decimal? ApprovedAmount = null,
    string? Reason = null);

public sealed record RejectVariationOrderRequest(
    string Reason);
