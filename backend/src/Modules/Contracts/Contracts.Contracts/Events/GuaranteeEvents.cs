using Construction.Messaging;

namespace Construction.Contracts.Contracts.Events;

/// <summary>
/// Published when an active guarantee reaches the 30-day or 7-day expiry alert window (Spec 09 §8.1, BR-CON-20).
/// </summary>
[EventType(EventTypeName)]
public sealed record GuaranteeExpiringV1(
    Guid GuaranteeId,
    Guid ContractId,
    Guid ProjectId,
    string GuaranteeType,
    decimal Amount,
    DateOnly ExpiryDate,
    int DaysLeft) : IIntegrationEvent
{
    public const string EventTypeName = "contracts.guarantee.expiring.v1";
}

