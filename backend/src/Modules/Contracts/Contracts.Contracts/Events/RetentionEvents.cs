using Construction.Messaging;

namespace Construction.Contracts.Contracts.Events;

/// <summary>
/// Published when a retention release request is approved (Spec 09 §8.1).
/// </summary>
[EventType(EventTypeName)]
public sealed record RetentionReleasedV1(
    Guid ReleaseId,
    Guid ContractId,
    Guid ProjectId,
    string Stage,
    decimal ApprovedAmount,
    DateOnly? ExpectedReceiptDate,
    string Status,
    string Currency) : IIntegrationEvent
{
    public const string EventTypeName = "contracts.retention.released.v1";
}
