using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Parties;

/// <summary>Append-only record of blocks, unblocks and block requests (Spec 02: core.party_block_history).</summary>
public sealed class PartyBlockHistory : ITenantScopedEntity
{
    public const string Block = "block";
    public const string Unblock = "unblock";
    public const string RequestBlock = "request_block";

    private PartyBlockHistory() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid PartyId { get; private set; }
    public string Action { get; private set; } = default!;
    public string? Scope { get; private set; }
    public string? ReasonCode { get; private set; }
    public string? ReasonText { get; private set; }
    public Guid ActorId { get; private set; }
    public DateTimeOffset At { get; private set; }
    public Guid? RequestId { get; private set; }

    public static PartyBlockHistory Create(
        TenantId tenantId, Guid partyId, string action, Guid actorId, DateTimeOffset at,
        string? scope = null, string? reasonCode = null, string? reasonText = null, Guid? requestId = null)
    {
        tenantId.EnsureValid();
        if (partyId == Guid.Empty) throw new ArgumentException("PartyId cannot be empty.", nameof(partyId));
        if (action is not (Block or Unblock or RequestBlock))
            throw new DomainRuleViolation("core.party_invalid_transition");

        return new PartyBlockHistory
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            PartyId = partyId,
            Action = action,
            ActorId = actorId,
            At = at,
            Scope = scope,
            ReasonCode = reasonCode,
            ReasonText = string.IsNullOrWhiteSpace(reasonText) ? null : reasonText.Trim(),
            RequestId = requestId
        };
    }
}
