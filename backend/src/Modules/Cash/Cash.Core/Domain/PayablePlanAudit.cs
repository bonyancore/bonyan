using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// CSH-201 audit trail for payable payment-date proposals, confirmations, rejections and planning.
/// </summary>
public sealed class PayablePlanAudit
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid PayableId { get; private set; }
    public string Action { get; private set; } = default!;
    public int? Priority { get; private set; }
    public DateOnly? ProposedPayDate { get; private set; }
    public DateOnly? PlannedPayDate { get; private set; }
    public string? Reason { get; private set; }
    public Guid ActorId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    private PayablePlanAudit() { }

    public static PayablePlanAudit Create(
        Guid tenantId,
        Guid projectId,
        Guid payableId,
        string action,
        int? priority,
        DateOnly? proposedPayDate,
        DateOnly? plannedPayDate,
        string? reason,
        Guid actorId,
        DateTimeOffset occurredAt) =>
        new()
        {
            Id = Ids.New(),
            TenantId = tenantId,
            ProjectId = projectId,
            PayableId = payableId,
            Action = action,
            Priority = priority,
            ProposedPayDate = proposedPayDate,
            PlannedPayDate = plannedPayDate,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            ActorId = actorId,
            OccurredAt = occurredAt
        };
}
