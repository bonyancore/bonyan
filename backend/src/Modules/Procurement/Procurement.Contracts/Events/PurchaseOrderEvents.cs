using System.Text.Json.Serialization;
using Construction.Messaging;

namespace Construction.Procurement.Contracts.Events;

[EventType(EventTypeName)]
public sealed record PurchaseOrderIssuedV1(
    Guid PoId,
    string PoNumber,
    int VersionNo,
    Guid ProjectId,
    Guid SupplierId,
    DateTimeOffset IssuedAt,
    DateOnly OrderDate,
    string? PaymentTermsCode,
    int CreditDays,
    decimal TotalAmount,
    decimal BaseTotalAmount,
    string Currency,
    decimal FxRate,
    IReadOnlyList<PurchaseOrderIssuedLineV1> Lines) : IIntegrationEvent
{
    public const string EventTypeName = "procurement.purchase_order.issued.v1";

    // The outbox keys the row by its aggregate, so the event carries the PO identity itself instead of
    // falling back to the project.
    [JsonIgnore] public Guid AggregateId => PoId;
}

public sealed record PurchaseOrderIssuedLineV1(
    int LineNo,
    Guid? PrLineId,
    Guid? MaterialId,
    Guid WorkPackageId,
    Guid CostCodeId,
    decimal Quantity,
    string UnitCode,
    decimal UnitPrice,
    decimal DiscountPct,
    decimal LineAmount,
    decimal BaseLineAmount,
    decimal LandedUnitPrice,
    int LeadTimeDays,
    DateOnly NeededByDate);

[EventType(EventTypeName)]
public sealed record PurchaseOrderChangedV1(
    Guid PoId,
    int VersionNo,
    int PreviousVersionNo,
    string Kind,
    string ChangeReason,
    decimal DeltaBaseAmount,
    IReadOnlyList<PurchaseOrderChangedLineV1> Lines) : IIntegrationEvent
{
    public const string EventTypeName = "procurement.purchase_order.changed.v1";

    [JsonIgnore] public Guid AggregateId => PoId;
}

public sealed record PurchaseOrderChangedLineV1(
    int LineNo,
    Guid? PrLineId,
    Guid? MaterialId,
    Guid WorkPackageId,
    Guid CostCodeId,
    decimal Quantity,
    string UnitCode,
    decimal UnitPrice,
    decimal DiscountPct,
    decimal LineAmount,
    decimal BaseLineAmount,
    decimal LineDeltaBaseAmount,
    decimal LandedUnitPrice,
    int LeadTimeDays,
    DateOnly NeededByDate);

[EventType(EventTypeName)]
public sealed record PurchaseOrderCancelledV1(
    Guid PoId,
    int VersionNo,
    string Reason,
    decimal ReleasedBaseAmount,
    IReadOnlyList<PurchaseOrderCancelledLineV1> Lines) : IIntegrationEvent
{
    public const string EventTypeName = "procurement.purchase_order.cancelled.v1";

    [JsonIgnore] public Guid AggregateId => PoId;
}

public sealed record PurchaseOrderCancelledLineV1(
    int LineNo,
    Guid WorkPackageId,
    Guid CostCodeId,
    decimal ReleasedBaseAmount);
