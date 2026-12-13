using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Planning.Core.Domain.Schedules;

public enum ScheduleStatus
{
    Active,
    Frozen
}

public sealed class Schedule : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private readonly List<Activity> _activities = [];
    private readonly List<ActivityDependency> _dependencies = [];

    private Schedule() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public string Name { get; private set; } = default!;
    public DateOnly StartDate { get; private set; }
    public DateOnly DataDate { get; private set; }
    public DateOnly? FinishDate { get; private set; }
    public bool IsDirty { get; private set; }
    public Guid? LastCalcRunId { get; private set; }
    public Guid? CurrentBaselineId { get; private set; }
    public int Revision { get; private set; }
    public ScheduleStatus Status { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public IReadOnlyCollection<Activity> Activities => _activities;
    public IReadOnlyCollection<ActivityDependency> Dependencies => _dependencies;

    public static Schedule Create(
        Guid id,
        TenantId tenantId,
        Guid projectId,
        string name,
        DateOnly startDate,
        DateOnly dataDate)
    {
        if (id == Guid.Empty || projectId == Guid.Empty)
            throw new DomainRuleViolation("planning.schedule_identity_invalid");

        tenantId.EnsureValid();
        var normalizedName = NormalizeName(name);
        if (startDate == default || dataDate == default || dataDate < startDate)
            throw new DomainRuleViolation("planning.schedule_date_required");

        return new Schedule
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            Name = normalizedName,
            StartDate = startDate,
            DataDate = dataDate,
            IsDirty = true,
            Revision = 1,
            Status = ScheduleStatus.Active
        };
    }

    public void Rename(string name)
    {
        EnsureEditable();
        Name = NormalizeName(name);
        MarkDirty();
    }

    public void ChangeStartDate(DateOnly startDate)
    {
        EnsureEditable();
        if (startDate == default || startDate > DataDate)
            throw new DomainRuleViolation("planning.schedule_date_required");

        StartDate = startDate;
        MarkDirty();
    }

    public void MoveDataDate(DateOnly dataDate)
    {
        EnsureEditable();
        if (dataDate == default || dataDate < StartDate)
            throw new DomainRuleViolation("planning.data_date_invalid");

        DataDate = dataDate;
        MarkDirty();
    }

    public void Update(string name, DateOnly? startDate, DateOnly? dataDate)
    {
        EnsureEditable();
        var nextStart = startDate ?? StartDate;
        var nextDataDate = dataDate ?? DataDate;
        if (nextStart == default || nextDataDate == default || nextDataDate < nextStart)
            throw new DomainRuleViolation("planning.data_date_invalid");

        Name = NormalizeName(name);
        StartDate = nextStart;
        DataDate = nextDataDate;
        MarkDirty();
    }

    public void AddActivity(Activity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        EnsureEditable();

        if (activity.TenantId != TenantId || activity.ScheduleId != Id || activity.ProjectId != ProjectId)
            throw new DomainRuleViolation("planning.activity_schedule_mismatch");

        if (_activities.Any(existing => !existing.IsDeleted && (existing.Id == activity.Id ||
                                        string.Equals(existing.WbsCode, activity.WbsCode, StringComparison.OrdinalIgnoreCase) ||
                                        string.Equals(existing.ActivityCode, activity.ActivityCode, StringComparison.OrdinalIgnoreCase))))
            throw new DomainRuleViolation("planning.activity_duplicate");

        if (activity.ParentActivityId is { } parentId)
        {
            var parent = _activities.SingleOrDefault(existing => existing.Id == parentId && !existing.IsDeleted);
            if (parent is null || parent.Type != ActivityType.Summary)
                throw new DomainRuleViolation("planning.activity_parent_invalid");

            var depth = 1;
            var current = parent;
            while (current.ParentActivityId is { } currentParentId)
            {
                depth++;
                current = _activities.SingleOrDefault(existing => existing.Id == currentParentId)
                    ?? throw new DomainRuleViolation("planning.activity_parent_invalid");
            }

            if (depth > 4)
                throw new DomainRuleViolation("planning.activity_hierarchy_depth_exceeded");
        }

        _activities.Add(activity);
        MarkDirty();
    }

    public void MarkInputsChanged()
    {
        EnsureEditable();
        MarkDirty();
    }

    public void AddDependency(ActivityDependency dependency)
    {
        ArgumentNullException.ThrowIfNull(dependency);
        EnsureEditable();

        if (dependency.TenantId != TenantId || dependency.ScheduleId != Id || dependency.ProjectId != ProjectId)
            throw new DomainRuleViolation("planning.dependency_schedule_mismatch");

        var predecessor = FindActivity(dependency.PredecessorActivityId);
        var successor = FindActivity(dependency.SuccessorActivityId);
        if (predecessor.Type == ActivityType.Summary || successor.Type == ActivityType.Summary)
            throw new DomainRuleViolation("planning.summary_dependency_invalid");

        if (_dependencies.Any(existing =>
                existing.PredecessorActivityId == dependency.PredecessorActivityId &&
                existing.SuccessorActivityId == dependency.SuccessorActivityId))
            throw new DomainRuleViolation("planning.dependency_duplicate");

        if (WouldCreateCycle(dependency.PredecessorActivityId, dependency.SuccessorActivityId))
            throw new DomainRuleViolation("planning.dependency_cycle");

        _dependencies.Add(dependency);
        MarkDirty();
    }

    public void RemoveDependency(Guid dependencyId)
    {
        EnsureEditable();
        var dependency = _dependencies.SingleOrDefault(item => item.Id == dependencyId)
            ?? throw new DomainRuleViolation("planning.dependency_not_found");

        _dependencies.Remove(dependency);
        MarkDirty();
    }

    public void RemoveActivity(Guid activityId)
    {
        EnsureEditable();
        var activity = FindActivity(activityId);

        if (_activities.Any(candidate => !candidate.IsDeleted && candidate.ParentActivityId == activityId))
            throw new DomainRuleViolation("planning.activity_has_children");

        if (_dependencies.Any(dependency =>
                dependency.PredecessorActivityId == activityId || dependency.SuccessorActivityId == activityId))
            throw new DomainRuleViolation("planning.activity_has_dependencies");

        activity.SoftDelete();
        MarkDirty();
    }

    public void ApplyCalculation(ScheduleCalculationResult result, Guid runId)
    {
        ArgumentNullException.ThrowIfNull(result);

        var activeActivities = _activities.Where(activity => !activity.IsDeleted).ToArray();
        if (result.Activities.Count != activeActivities.Length ||
            result.Activities.Select(item => item.ActivityId).Distinct().Count() != activeActivities.Length ||
            activeActivities.Any(activity => result.Activities.All(item => item.ActivityId != activity.Id)))
            throw new DomainRuleViolation("planning.calculation_result_incomplete");

        foreach (var calculation in result.Activities)
        {
            var activity = FindActivity(calculation.ActivityId);
            activity.ApplyCalculation(
                calculation.EarlyStart,
                calculation.EarlyFinish,
                calculation.LateStart,
                calculation.LateFinish,
                calculation.TotalFloatDays);
        }

        MarkCalculationComplete(runId, result.ProjectFinish);
    }

    public void MarkCalculationComplete(Guid runId, DateOnly finishDate)
    {
        if (runId == Guid.Empty)
            throw new DomainRuleViolation("planning.calc_run_identity_invalid");

        FinishDate = finishDate;
        LastCalcRunId = runId;
        IsDirty = false;
    }

    public void SetCurrentBaseline(Guid baselineId) => CurrentBaselineId = baselineId;

    public void Freeze()
    {
        Status = ScheduleStatus.Frozen;
    }

    public void Unfreeze()
    {
        Status = ScheduleStatus.Active;
    }

    private Activity FindActivity(Guid id) => _activities.SingleOrDefault(activity =>
            activity.Id == id && !activity.IsDeleted)
        ?? throw new DomainRuleViolation("planning.activity_not_found");

    private bool WouldCreateCycle(Guid predecessorId, Guid successorId)
    {
        var outgoing = _dependencies
            .GroupBy(dependency => dependency.PredecessorActivityId)
            .ToDictionary(group => group.Key, group => group.Select(item => item.SuccessorActivityId).ToArray());
        var pending = new Stack<Guid>();
        var visited = new HashSet<Guid>();
        pending.Push(successorId);

        while (pending.TryPop(out var current))
        {
            if (!visited.Add(current))
                continue;

            if (current == predecessorId)
                return true;

            if (outgoing.TryGetValue(current, out var successors))
            {
                foreach (var next in successors)
                    pending.Push(next);
            }
        }

        return false;
    }

    private void EnsureEditable()
    {
        if (Status == ScheduleStatus.Frozen)
            throw new DomainRuleViolation("planning.schedule_frozen");
    }

    private void MarkDirty()
    {
        IsDirty = true;
        Revision++;
        FinishDate = null;
        LastCalcRunId = null;
    }

    private static string NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainRuleViolation("planning.schedule_name_required");

        return name.Trim();
    }
}
