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

/// <summary>A reported progress entry before verification. Corrections link back to the superseded record.</summary>
[EventType(EventTypeName)]
public sealed record ProgressRecordedV1(
    Guid ProgressRecordId, int Version, Guid WorkPackageId, Guid ActivityId, Guid? ZoneId,
    DateOnly EntryDate, string Method, decimal? QuantityDone, decimal? CumulativeQuantity, string? UnitCode,
    decimal ReportedPct, Guid EnteredBy, Guid? SupersedesProgressRecordId, string? CorrectionReason) : IIntegrationEvent
{
    public const string EventTypeName = "planning.progress.recorded.v1";
    [JsonIgnore] public Guid AggregateId => ProgressRecordId;
}

public sealed record ConfirmedSiteRequestLineV1(
    Guid LineId, int LineNo, Guid CostCodeId, Guid? MaterialId, string? ItemDescription, string? Specification,
    decimal Quantity, string UnitCode, DateOnly NeededByDate, decimal EstimatedUnitPrice,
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

[EventType(EventTypeName)]
public sealed record SiteRequestCompletedV1(
    Guid SiteRequestId, string RequestNo, Guid ProjectId, Guid? PurchaseRequestId) : IIntegrationEvent
{
    public const string EventTypeName = "planning.site_request.completed.v1";
    [JsonIgnore] public Guid AggregateId => SiteRequestId;
}

[EventType(EventTypeName)]
public sealed record SiteRequestCancelledV1(
    Guid SiteRequestId, string RequestNo, Guid ProjectId) : IIntegrationEvent
{
    public const string EventTypeName = "planning.site_request.cancelled.v1";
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

public sealed record BaselinePointV1(DateOnly Date, decimal PlannedPct);

public sealed record BaselineWorkPackageV1(
    Guid WorkPackageId, DateOnly PlannedStart, DateOnly PlannedFinish, decimal Weight,
    IReadOnlyList<BaselinePointV1> Points);

/// <summary>
/// The first baseline of a project was approved. When CurvesInline is false the payload was too large:
/// points are empty and consumers read them through IPlannedProgressQuery.GetCurveAsync.
/// </summary>
[EventType(EventTypeName)]
public sealed record ScheduleBaselinedV1(
    Guid ScheduleId, Guid BaselineId, string BaselineNo, int Version, DateOnly ProjectStart,
    DateOnly ProjectFinish, int FormulaVersion, bool CurvesInline,
    IReadOnlyList<BaselineWorkPackageV1> WorkPackages, IReadOnlyList<BaselinePointV1> ProjectPoints) : IIntegrationEvent
{
    public const string EventTypeName = "planning.schedule.baselined.v1";
    [JsonIgnore] public Guid AggregateId => BaselineId;
}

/// <summary>A later baseline replaced the current one.</summary>
[EventType(EventTypeName)]
public sealed record ScheduleRevisedV1(
    Guid ScheduleId, Guid BaselineId, string BaselineNo, int Version, DateOnly ProjectStart,
    DateOnly ProjectFinish, int FormulaVersion, bool CurvesInline,
    IReadOnlyList<BaselineWorkPackageV1> WorkPackages, IReadOnlyList<BaselinePointV1> ProjectPoints,
    Guid PreviousBaselineId, string ChangeReason, string? ReasonCategory, int FinishShiftDays) : IIntegrationEvent
{
    public const string EventTypeName = "planning.schedule.revised.v1";
    [JsonIgnore] public Guid AggregateId => BaselineId;
}
