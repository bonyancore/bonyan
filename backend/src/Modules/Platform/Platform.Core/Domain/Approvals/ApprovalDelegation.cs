using Construction.Kernel;

namespace Construction.Platform.Core.Domain.Approvals;

/// <summary>
/// PLT-216b: time-boxed approval authority delegation from a delegator to a delegate, optionally
/// limited to a record-type scope. Revocation is terminal.
/// </summary>
public sealed class ApprovalDelegation
{
    public const int MaxScopeLength = 100;

    private ApprovalDelegation() { }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid DelegatorId { get; private set; }
    public Guid DelegateId { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset? EndsAt { get; private set; }
    public string? Scope { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public Guid? RevokedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static ApprovalDelegation Create(
        Guid id,
        Guid tenantId,
        Guid delegatorId,
        Guid delegateId,
        DateTimeOffset startsAt,
        DateTimeOffset? endsAt,
        string? scope,
        DateTimeOffset now)
    {
        if (id == Guid.Empty || tenantId == Guid.Empty || delegatorId == Guid.Empty || delegateId == Guid.Empty)
        {
            throw new DomainRuleViolation("platform.approval_delegation_invalid", "Delegation identity is required.");
        }

        if (delegatorId == delegateId)
        {
            throw new DomainRuleViolation("platform.approval_delegation_invalid", "A user cannot delegate to themselves.");
        }

        if (endsAt is not null && endsAt <= startsAt)
        {
            throw new DomainRuleViolation("platform.approval_delegation_invalid", "The delegation end must be after its start.");
        }

        var normalizedScope = string.IsNullOrWhiteSpace(scope) ? null : scope.Trim().ToLowerInvariant();
        if (normalizedScope is { Length: > MaxScopeLength })
        {
            throw new DomainRuleViolation("platform.approval_delegation_invalid", "The delegation scope is too long.");
        }

        return new ApprovalDelegation
        {
            Id = id,
            TenantId = tenantId,
            DelegatorId = delegatorId,
            DelegateId = delegateId,
            StartsAt = startsAt,
            EndsAt = endsAt,
            Scope = normalizedScope,
            CreatedAt = now
        };
    }

    public bool IsActiveAt(DateTimeOffset now) =>
        RevokedAt is null && now >= StartsAt && (EndsAt is null || now <= EndsAt.Value);

    public bool MatchesRecordType(string recordType)
    {
        if (string.IsNullOrWhiteSpace(recordType))
        {
            return false;
        }

        if (Scope is null)
        {
            return true;
        }

        var type = recordType.Trim().ToLowerInvariant();
        return type == Scope
            || type.StartsWith(Scope + ".", StringComparison.Ordinal)
            || type.Split('.')[0] == Scope;
    }

    public void Revoke(Guid actorId, DateTimeOffset now)
    {
        if (RevokedAt is not null)
        {
            throw new DomainRuleViolation("platform.approval_invalid_state", "The delegation is already revoked.");
        }

        RevokedAt = now;
        RevokedBy = actorId;
    }
}
