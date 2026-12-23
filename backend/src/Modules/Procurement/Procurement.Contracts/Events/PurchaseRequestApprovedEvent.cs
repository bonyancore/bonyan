using Construction.Messaging;

namespace Construction.Procurement.Contracts;

[EventType(EventTypeName)]
public sealed record PurchaseRequestApprovedEvent(
    Guid Id,
    string PrNumber,
    Guid ProjectId,
    IReadOnlyList<PurchaseRequestApprovedLine> Lines)
{
    public const string EventTypeName = "procurement.purchase_request.approved.v1";
}

[EventType(EventTypeName)]
public sealed record PurchaseRequestCancelledV1(
    Guid RequestId,
    string PrNumber,
    Guid ProjectId,
    string? Reason) : IIntegrationEvent
{
    public const string EventTypeName = "procurement.purchase_request.cancelled.v1";
}

public sealed record PurchaseRequestApprovedLine(
    Guid LineId,
    Guid WorkPackageId,
    Guid CostCodeId,
    Guid? MaterialId,
    string Description,
    decimal Quantity,
    string UnitCode,
    string Route);
