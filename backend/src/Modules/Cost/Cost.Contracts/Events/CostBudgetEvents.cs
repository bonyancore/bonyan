using System.Text.Json.Serialization;
using Construction.Messaging;

namespace Construction.Cost.Contracts.Events;

/// <summary>
/// The five cost categories of a budget line (BR-CST-03). Kept as a nested object so a consumer
/// reads one line's split without re-deriving it from five sibling fields.
/// </summary>
public sealed record BudgetCategoryAmountsV1(
    decimal Material,
    decimal Labour,
    decimal Subcontract,
    decimal Equipment,
    decimal Other);

/// <summary>
/// One budget line as published to other modules. Ids and amounts only: no names, no free text
/// (T-206e-S01), because the payload crosses the module boundary.
/// </summary>
public sealed record BudgetLineV1(
    Guid WorkPackageId,
    Guid CostCodeId,
    decimal TotalAmount,
    BudgetCategoryAmountsV1 CategoryAmounts,
    decimal? BudgetQty,
    string? UnitCode);

/// <summary>
/// <c>cost.budget.approved.v1</c>: the first approved version of a project budget. Published in the
/// same transaction as the approval that produced it (spec 08 §8.1).
/// </summary>
[EventType(EventTypeName)]
public sealed record BudgetApprovedV1(
    Guid BudgetId,
    Guid ProjectId,
    int Version,
    decimal TotalAmount,
    string Currency,
    IReadOnlyList<BudgetLineV1> Lines) : IIntegrationEvent
{
    public const string EventTypeName = "cost.budget.approved.v1";

    /// <summary>
    /// The outbox keys per-aggregate ordering on this value, and it must be the budget, not the
    /// project (T-206e-I04). It is not serialised: <see cref="BudgetId"/> already carries it.
    /// </summary>
    [JsonIgnore]
    public Guid AggregateId => BudgetId;
}

/// <summary>
/// <c>cost.budget.revised.v1</c>: version 2 or later of a budget was approved, replacing the
/// version named in <see cref="PreviousVersion"/>. Adds the revision context to the approved shape.
/// </summary>
[EventType(EventTypeName)]
public sealed record BudgetRevisedV1(
    Guid BudgetId,
    Guid ProjectId,
    int Version,
    int PreviousVersion,
    string Kind,
    string ChangeReason,
    decimal TotalAmount,
    string Currency,
    IReadOnlyList<BudgetLineV1> Lines) : IIntegrationEvent
{
    public const string EventTypeName = "cost.budget.revised.v1";

    /// <summary>The only revision kind this release publishes (decision D-206-1).</summary>
    public const string RevisionKind = "revision";

    /// <summary>Per-aggregate ordering key; not serialised (see <see cref="BudgetApprovedV1.AggregateId"/>).</summary>
    [JsonIgnore]
    public Guid AggregateId => BudgetId;
}
