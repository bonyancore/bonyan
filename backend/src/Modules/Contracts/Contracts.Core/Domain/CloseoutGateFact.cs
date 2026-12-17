using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Replicated closeout gate fact (<c>contracts.closeout_gate_facts</c>, Spec 09 §4.37, §8.2).
/// One row per <c>(tenant_id, project_id, handover_type)</c>, upserted idempotently by closeout events.
/// </summary>
public sealed class CloseoutGateFact : ITenantScopedEntity
{
    private CloseoutGateFact() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public CloseoutHandoverType HandoverType { get; private set; }
    public Guid? HandoverPackageId { get; private set; }
    public DateOnly? HandoverCompletedOn { get; private set; }
    public int OpenCriticalPunchCount { get; private set; }
    public int OpenPunchCount { get; private set; }
    public DateTimeOffset AsOf { get; private set; }
    public Guid LastEventId { get; private set; }

    public static CloseoutGateFact CreateFromHandover(
        TenantId tenantId,
        Guid projectId,
        CloseoutHandoverType handoverType,
        Guid handoverPackageId,
        DateOnly handoverCompletedOn,
        int openCriticalPunchCount,
        int openPunchCount,
        DateTimeOffset asOf,
        Guid eventId) => new()
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ProjectId = projectId,
            HandoverType = handoverType,
            HandoverPackageId = handoverPackageId,
            HandoverCompletedOn = handoverCompletedOn,
            OpenCriticalPunchCount = Math.Max(0, openCriticalPunchCount),
            OpenPunchCount = Math.Max(0, openPunchCount),
            AsOf = asOf,
            LastEventId = eventId
        };

    public static CloseoutGateFact CreateFromPunchCounts(
        TenantId tenantId,
        Guid projectId,
        CloseoutHandoverType handoverType,
        int openCriticalPunchCount,
        int openPunchCount,
        DateTimeOffset asOf,
        Guid eventId) => new()
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ProjectId = projectId,
            HandoverType = handoverType,
            HandoverPackageId = null,
            HandoverCompletedOn = null,
            OpenCriticalPunchCount = Math.Max(0, openCriticalPunchCount),
            OpenPunchCount = Math.Max(0, openPunchCount),
            AsOf = asOf,
            LastEventId = eventId
        };

    public void ApplyHandoverCompleted(
        Guid handoverPackageId,
        DateOnly handoverCompletedOn,
        int openCriticalPunchCount,
        int openPunchCount,
        DateTimeOffset asOf,
        Guid eventId)
    {
        if (LastEventId == eventId)
        {
            return;
        }

        HandoverPackageId = handoverPackageId;
        HandoverCompletedOn = handoverCompletedOn;
        OpenCriticalPunchCount = Math.Max(0, openCriticalPunchCount);
        OpenPunchCount = Math.Max(0, openPunchCount);
        AsOf = asOf;
        LastEventId = eventId;
    }

    public void ApplyPunchCounts(
        int openCriticalPunchCount,
        int openPunchCount,
        DateTimeOffset asOf,
        Guid eventId)
    {
        if (LastEventId == eventId)
        {
            return;
        }

        OpenCriticalPunchCount = Math.Max(0, openCriticalPunchCount);
        OpenPunchCount = Math.Max(0, openPunchCount);
        AsOf = asOf;
        LastEventId = eventId;
    }
}
