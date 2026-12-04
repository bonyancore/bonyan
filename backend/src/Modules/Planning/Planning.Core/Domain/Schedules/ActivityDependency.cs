using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Planning.Core.Domain.Schedules;

public sealed class ActivityDependency : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private ActivityDependency() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ScheduleId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid PredecessorActivityId { get; private set; }
    public Guid SuccessorActivityId { get; private set; }
    public DependencyType Type { get; private set; }
    public int LagDays { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static ActivityDependency Create(
        Guid id,
        TenantId tenantId,
        Guid scheduleId,
        Guid projectId,
        Guid predecessorActivityId,
        Guid successorActivityId,
        DependencyType type,
        int lagDays)
    {
        if (id == Guid.Empty || scheduleId == Guid.Empty || projectId == Guid.Empty ||
            predecessorActivityId == Guid.Empty || successorActivityId == Guid.Empty ||
            predecessorActivityId == successorActivityId)
            throw new DomainRuleViolation("planning.dependency_identity_invalid");

        tenantId.EnsureValid();
        if (!Enum.IsDefined(type))
            throw new DomainRuleViolation("planning.dependency_invalid");
        if (Math.Abs((long)lagDays) > 365)
            throw new DomainRuleViolation("planning.dependency_lag_invalid");

        return new ActivityDependency
        {
            Id = id,
            TenantId = tenantId,
            ScheduleId = scheduleId,
            ProjectId = projectId,
            PredecessorActivityId = predecessorActivityId,
            SuccessorActivityId = successorActivityId,
            Type = type,
            LagDays = lagDays
        };
    }
}
