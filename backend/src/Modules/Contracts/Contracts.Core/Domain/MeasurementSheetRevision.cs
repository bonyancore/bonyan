using Construction.Contracts.Contracts;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Append-only revision record for a <see cref="MeasurementSheet"/> (Spec 09 §5.2, G12).
/// Captures actor, timestamp, action, and before/after status and details.
/// </summary>
public sealed class MeasurementSheetRevision : ITenantScopedEntity, IAuditableEntity
{
    private MeasurementSheetRevision() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid SheetId { get; private set; }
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

    public static MeasurementSheetRevision Create(
        TenantId tenantId,
        Guid sheetId,
        string action,
        Guid? actorId,
        DateTimeOffset occurredAt,
        string? previousStatus,
        string? newStatus,
        string? details)
    {
        return new MeasurementSheetRevision
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            SheetId = sheetId,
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