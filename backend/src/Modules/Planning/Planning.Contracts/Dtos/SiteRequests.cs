using System.Text.Json.Serialization;

namespace Construction.Planning.Contracts.Dtos;

public sealed record SiteRequestLineInput(Guid CostCodeId, Guid? MaterialId, string? ItemDescription,
    decimal Quantity, string UnitCode, DateOnly NeededByDate, decimal EstimatedUnitPrice);
public sealed record CreateSiteRequestInput(Guid ProjectId, Guid WorkPackageId, Guid? ActivityId, Guid? ZoneId,
    Guid ClientRequestId, DateOnly NeededByDate, string RequestType, string Priority, string Currency,
    IReadOnlyList<SiteRequestLineInput> Lines, string? Notes = null);
public sealed record ConfirmSiteRequestLineInput(Guid LineId, decimal Quantity, DateOnly NeededByDate);
public sealed record ConfirmSiteRequestInput(IReadOnlyList<ConfirmSiteRequestLineInput>? Lines, bool OverBudgetAcknowledged);
public sealed record SiteRequestDecisionInput(string Reason);
public sealed record SiteRequestLineDto(Guid Id, int LineNo, Guid CostCodeId, Guid? MaterialId,
    string? ItemDescription, decimal Quantity, string UnitCode, DateOnly NeededByDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? EstimatedUnitPrice);
public sealed record SiteRequestDto(Guid Id, string RequestNo, Guid ProjectId, Guid WorkPackageId,
    Guid? ActivityId, Guid? ZoneId, Guid ClientRequestId, Guid RequestedBy, Guid? ConfirmedBy,
    DateOnly NeededByDate, string RequestType, string Priority, string Currency, string Status,
    string? DecisionNote, string? Notes, IReadOnlyList<SiteRequestLineDto> Lines, uint RowVersion,
    Guid? PurchaseRequestId = null);
