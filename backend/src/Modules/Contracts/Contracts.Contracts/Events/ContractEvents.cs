using Construction.Messaging;

namespace Construction.Contracts.Contracts.Events;

/// <summary>
/// Published when client contract version 1 is signed (Spec 09 §8.1).
/// </summary>
[EventType("contracts.contract.signed.v1")]
public sealed record ContractSignedV1(
    Guid ContractId,
    Guid VersionId,
    Guid ProjectId,
    Guid ClientPartyId,
    string ContractNumber,
    string ContractType,
    string Currency,
    decimal Value,
    DateOnly StartDate,
    DateOnly CompletionDate,
    decimal RetentionPct,
    decimal AdvancePct,
    decimal AdvanceRecoveryPct,
    decimal VatRatePct,
    int PaymentTermsDays,
    decimal BoqTotal,
    DateOnly SignedDate) : IIntegrationEvent;
