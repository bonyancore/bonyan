using System.Text.Json.Serialization;
using Construction.Messaging;

namespace Construction.Cash.Contracts.Events;

/// <summary>
/// <c>cash.forecast.refreshed.v1</c>: published whenever a 13-week cash forecast is generated
/// for a project. Consumers (e.g. Reporting, Notifications) use this to refresh dashboards.
/// Spec 10 §3.
/// </summary>
[EventType(EventTypeName)]
public sealed record ForecastRefreshedV1(
    Guid ProjectId,
    DateOnly StartWeek,
    int Weeks,
    decimal LowestBalance,
    int DeficitWeeks,
    DateOnly GeneratedAt) : IIntegrationEvent
{
    public const string EventTypeName = "cash.forecast.refreshed.v1";

    [JsonIgnore]
    public Guid AggregateId => ProjectId;
}

/// <summary>
/// <c>cash.shortfall.detected.v1</c>: published when at least one week in the forecast has
/// <c>closing_balance &lt; floor_amount</c>. Used to trigger alerts and risk workflows.
/// Spec 10 §3: shortfall is defined as closing &lt; floor, even if closing is positive.
/// </summary>
[EventType(EventTypeName)]
public sealed record ShortfallDetectedV1(
    Guid ProjectId,
    DateOnly StartWeek,
    int ShortfallWeekCount,
    decimal LowestBalance,
    DateOnly FirstShortfallWeek,
    decimal FloorAmount) : IIntegrationEvent
{
    public const string EventTypeName = "cash.shortfall.detected.v1";

    [JsonIgnore]
    public Guid AggregateId => ProjectId;
}
