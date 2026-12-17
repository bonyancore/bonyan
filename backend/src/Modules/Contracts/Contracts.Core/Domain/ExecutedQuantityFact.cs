using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Replicated verified-progress fact from Planning (<c>planning.progress.verified.v1</c>, Spec 09 §4.11).
/// Append-only per <c>(tenant_id, progress_record_id, version)</c>.
/// </summary>
public sealed class ExecutedQuantityFact : ITenantScopedEntity
{
    private ExecutedQuantityFact() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid WorkPackageId { get; private set; }
    public Guid? ActivityId { get; private set; }
    public Guid ProgressRecordId { get; private set; }
    public int Version { get; private set; }
    public decimal ExecutedQty { get; private set; }
    public string UnitCode { get; private set; } = string.Empty;
    public decimal? ProgressPct { get; private set; }
    public bool IsVerified { get; private set; }
    public Guid? VerifiedBy { get; private set; }
    public DateTimeOffset? VerifiedAt { get; private set; }
    public DateOnly RecordedOn { get; private set; }
    public Guid EventId { get; private set; }

    public static ExecutedQuantityFact CreateVerified(
        TenantId tenantId,
        Guid projectId,
        Guid workPackageId,
        Guid? activityId,
        Guid progressRecordId,
        int version,
        decimal executedQty,
        string unitCode,
        decimal? progressPct,
        Guid verifiedBy,
        DateTimeOffset verifiedAt,
        DateOnly recordedOn,
        Guid eventId)
    {
        return new ExecutedQuantityFact
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ProjectId = projectId,
            WorkPackageId = workPackageId,
            ActivityId = activityId,
            ProgressRecordId = progressRecordId,
            Version = version,
            ExecutedQty = Math.Round(executedQty, 4, MidpointRounding.AwayFromZero),
            UnitCode = string.IsNullOrWhiteSpace(unitCode) ? "unit" : unitCode.Trim().ToUpperInvariant(),
            ProgressPct = progressPct,
            IsVerified = true,
            VerifiedBy = verifiedBy,
            VerifiedAt = verifiedAt,
            RecordedOn = recordedOn,
            EventId = eventId
        };
    }
}
