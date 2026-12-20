using Construction.Contracts.Contracts;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Append-only history record for a <see cref="PaymentApplication"/> (Spec 09 §8.1, G14).
/// </summary>
public sealed class PaymentApplicationHistory : ITenantScopedEntity, IAuditableEntity
{
    private PaymentApplicationHistory() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ApplicationId { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public Guid? ActorId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public string? PreviousStatus { get; private set; }
    public string? NewStatus { get; private set; }
    public string? Details { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static PaymentApplicationHistory Create(
        TenantId tenantId,
        Guid applicationId,
        string action,
        Guid? actorId,
        DateTimeOffset occurredAt,
        string? previousStatus,
        string? newStatus,
        string? details)
    {
        return new PaymentApplicationHistory
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ApplicationId = applicationId,
            Action = (action ?? string.Empty).Trim(),
            ActorId = actorId,
            OccurredAt = occurredAt,
            PreviousStatus = string.IsNullOrWhiteSpace(previousStatus) ? null : previousStatus.Trim(),
            NewStatus = string.IsNullOrWhiteSpace(newStatus) ? null : newStatus.Trim(),
            Details = string.IsNullOrWhiteSpace(details) ? null : details.Trim(),
            CreatedAt = occurredAt.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = occurredAt.UtcDateTime,
            UpdatedBy = actorId
        };
    }
}