using Construction.Messaging;

namespace Construction.Contracts.Contracts.Events;

/// <summary>
/// Published once when a contract variation order is approved (Phase 5.2 / Spec 09).
/// Downstream consumers (e.g. Cost) treat this as a budget revision proposal — never as an
/// automatic cost ledger posting.
/// </summary>
[EventType(EventTypeName)]
public sealed record VariationOrderApprovedV1(
    Guid VariationOrderId,
    string VariationNumber,
    Guid ContractId,
    Guid ProjectId,
    string VariationType,
    decimal ApprovedAmount,
    string Currency,
    int? TimeImpactDays,
    Guid? BoqItemId,
    Guid ApprovedBy,
    DateTimeOffset ApprovedAt) : IIntegrationEvent
{
    public const string EventTypeName = "contracts.variation.approved.v1";
}
