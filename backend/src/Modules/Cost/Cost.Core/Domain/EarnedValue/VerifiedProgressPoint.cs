using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.EarnedValue;

/// <summary>
/// Append-only projection of a verified Planning progress fact used by Cost earned-value queries.
/// The source event remains authoritative; this row keeps the Cost read model tenant-local.
/// </summary>
public sealed class VerifiedProgressPoint : ITenantScopedEntity
{
    private VerifiedProgressPoint() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid WorkPackageId { get; private set; }
    public Guid ActivityId { get; private set; }
    public Guid ProgressRecordId { get; private set; }
    public int Version { get; private set; }
    public DateOnly AsOfDate { get; private set; }
    public decimal Percentage { get; private set; }
    public Guid EventId { get; private set; }
    public Guid? SupersedesProgressRecordId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    public static VerifiedProgressPoint Create(
        Guid id,
        TenantId tenantId,
        Guid projectId,
        Guid workPackageId,
        Guid activityId,
        Guid progressRecordId,
        int version,
        DateOnly asOfDate,
        decimal percentage,
        Guid eventId,
        Guid? supersedesProgressRecordId,
        DateTimeOffset occurredAt)
    {
        tenantId.EnsureValid();
        if (id == Guid.Empty || projectId == Guid.Empty || workPackageId == Guid.Empty
            || activityId == Guid.Empty || progressRecordId == Guid.Empty || eventId == Guid.Empty)
        {
            throw new ArgumentException("Progress projection identifiers must be non-empty.");
        }
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);

        if (percentage is < 0m or > 100m)
        {
            throw new ArgumentOutOfRangeException(nameof(percentage));
        }

        return new VerifiedProgressPoint
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            WorkPackageId = workPackageId,
            ActivityId = activityId,
            ProgressRecordId = progressRecordId,
            Version = version,
            AsOfDate = asOfDate,
            Percentage = percentage,
            EventId = eventId,
            SupersedesProgressRecordId = supersedesProgressRecordId,
            OccurredAt = occurredAt
        };
    }
}


