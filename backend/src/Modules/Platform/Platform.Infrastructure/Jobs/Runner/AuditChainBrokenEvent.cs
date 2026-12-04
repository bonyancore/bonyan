using Construction.Messaging;

namespace Construction.Platform.Infrastructure.Jobs.Runner;

/// <summary>
/// Outbox integration event emitted when <see cref="AuditChainVerifyJob"/> detects a broken
/// or tampered audit hash chain (Spec 01 §6.4 BR-PLT-33, §9).
/// </summary>
[EventType(EventTypeName)]
public sealed record AuditChainBrokenEvent(
    Guid TenantId,
    Guid? FirstBrokenId,
    string FailureReason,
    int CheckedCount,
    long? RangeStartSeq,
    long? RangeEndSeq,
    DateTimeOffset DetectedAtUtc) : IIntegrationEvent
{
    public const string EventTypeName = "platform.audit_chain_broken";
}
