using Construction.Cash.Contracts;
using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// CSH-207: immutable audit trail entry for an expected-date override on a receivable.
/// </summary>
public sealed class ReceivableDateOverride
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid ReceivableId { get; private set; }
    public DateOnly OldExpectedDate { get; private set; }
    public DateOnly NewExpectedDate { get; private set; }
    public string Reason { get; private set; } = default!;
    public Guid ActorId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private ReceivableDateOverride() { }

    public static ReceivableDateOverride Create(
        Guid tenantId,
        Guid projectId,
        Guid receivableId,
        DateOnly oldExpectedDate,
        DateOnly newExpectedDate,
        string reason,
        Guid actorId,
        DateTimeOffset createdAt)
    {
        if (receivableId == Guid.Empty)
            throw new DomainRuleViolation(CashErrorCodes.ReceivableNotFound, CashErrorCodes.English(CashErrorCodes.ReceivableNotFound));
        if (oldExpectedDate == newExpectedDate)
            throw new DomainRuleViolation(
                CashErrorCodes.ReceivableOverrideDateUnchanged,
                CashErrorCodes.English(CashErrorCodes.ReceivableOverrideDateUnchanged));
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation(
                CashErrorCodes.ReceivableOverrideReasonRequired,
                CashErrorCodes.English(CashErrorCodes.ReceivableOverrideReasonRequired));

        return new ReceivableDateOverride
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ProjectId = projectId,
            ReceivableId = receivableId,
            OldExpectedDate = oldExpectedDate,
            NewExpectedDate = newExpectedDate,
            Reason = reason.Trim(),
            ActorId = actorId,
            CreatedAt = createdAt
        };
    }
}
