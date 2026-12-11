using System.Text.Json.Serialization;
using Construction.Messaging;

namespace Construction.Planning.Contracts.Events;

/// <summary>A versioned fact emitted when an entered progress record is verified.</summary>
[EventType(EventTypeName)]
public sealed record ProgressVerifiedV1(
    Guid ProgressRecordId, int Version, Guid WorkPackageId, Guid ActivityId, Guid? ZoneId,
    DateOnly EntryDate, decimal? VerifiedQty, decimal? VerifiedCumulativeQty, string? UnitCode,
    decimal ActivityPctVerified, decimal WpPctVerified, decimal ProjectPctVerified,
    string WeightBasis, DateOnly AsOfDate, Guid VerifiedBy, bool SelfVerified,
    bool AutoVerified, Guid? SupersedesProgressRecordId) : IIntegrationEvent
{
    public const string EventTypeName = "planning.progress.verified.v1";
    [JsonIgnore] public Guid AggregateId => ProgressRecordId;
}

public sealed record ConfirmedSiteRequestLineV1(
    Guid LineId, int LineNo, Guid CostCodeId, Guid? MaterialId, string? ItemDescription, string? Specification,
    decimal Quantity, string UnitCode, DateOnly NeededByDate, decimal? EstimatedUnitPrice,
    IReadOnlyList<Guid> PhotoFileIds);

/// <summary>Confirmed request, including the fields needed by Procurement to create a PR draft.</summary>
[EventType(EventTypeName)]
public sealed record SiteRequestConfirmedV1(
    Guid SiteRequestId, string RequestNo, string RequestType, Guid WorkPackageId, string Currency,
    Guid? ActivityId, Guid? ZoneId, DateOnly NeededByDate, string Priority,
    Guid RequestedBy, Guid ConfirmedBy, string BudgetStatus, bool OverBudgetAcknowledged,
    string? Notes, IReadOnlyList<ConfirmedSiteRequestLineV1> Lines) : IIntegrationEvent
{
    public const string EventTypeName = "planning.site_request.confirmed.v1";
    [JsonIgnore] public Guid AggregateId => SiteRequestId;
}

public sealed record DailyReportDeliveryV1(
    Guid? MaterialId, string Description, decimal Quantity, string UnitCode, Guid? GoodsReceiptId);

[EventType(EventTypeName)]
public sealed record DailyReportSubmittedV1(
    Guid DailyReportId, string ReportNo, DateOnly ReportDate, string Weather, bool WorkStopped,
    int ManpowerTotal, int QuantityLinesCount, int BlockersCount, int PhotoCount, bool IsLate,
    IReadOnlyList<DailyReportDeliveryV1> Deliveries, Guid SubmittedBy) : IIntegrationEvent
{
    public const string EventTypeName = "planning.daily_report.submitted.v1";
    [JsonIgnore] public Guid AggregateId => DailyReportId;
}
