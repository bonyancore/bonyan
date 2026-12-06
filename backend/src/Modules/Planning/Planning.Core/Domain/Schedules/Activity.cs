using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Planning.Core.Domain.Schedules;

/// <summary>A schedulable task, milestone, or summary row within a project's working schedule.</summary>
public sealed class Activity : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private Activity() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ScheduleId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid? WorkPackageId { get; private set; }
    public Guid? ZoneId { get; private set; }
    public Guid? ParentActivityId { get; private set; }
    public string WbsCode { get; private set; } = default!;
    public string ActivityCode { get; private set; } = default!;
    public string? NameAr { get; private set; }
    public string? NameEn { get; private set; }
    public ActivityType Type { get; private set; }
    public int DurationDays { get; private set; }
    public decimal? PlannedQuantity { get; private set; }
    public string? UnitCode { get; private set; }
    public DateOnly? PlannedStart { get; private set; }
    public DateOnly? PlannedFinish { get; private set; }
    public DateOnly? EarlyStart { get; private set; }
    public DateOnly? EarlyFinish { get; private set; }
    public DateOnly? LateStart { get; private set; }
    public DateOnly? LateFinish { get; private set; }
    public int? TotalFloatDays { get; private set; }
    public bool IsCritical { get; private set; }
    public bool IsPinned { get; private set; }
    public Guid? ResponsibleUserId { get; private set; }
    public bool IsDeleted { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static Activity Create(
        Guid id,
        TenantId tenantId,
        Guid scheduleId,
        Guid projectId,
        string wbsCode,
        string activityCode,
        string? nameAr,
        string? nameEn,
        ActivityType type,
        int durationDays,
        Guid? workPackageId = null,
        Guid? zoneId = null,
        Guid? parentActivityId = null,
        decimal? plannedQuantity = null,
        string? unitCode = null,
        DateOnly? plannedStart = null,
        DateOnly? plannedFinish = null,
        Guid? responsibleUserId = null)
    {
        if (id == Guid.Empty || scheduleId == Guid.Empty || projectId == Guid.Empty)
            throw new DomainRuleViolation("planning.activity_identity_invalid");

        if (!Enum.IsDefined(type))
            throw new DomainRuleViolation("planning.activity_type_invalid");

        if (workPackageId == Guid.Empty || zoneId == Guid.Empty || parentActivityId == Guid.Empty ||
            responsibleUserId == Guid.Empty)
            throw new DomainRuleViolation("planning.activity_reference_invalid");

        tenantId.EnsureValid();
        var normalizedWbs = NormalizeRequired(wbsCode, "planning.activity_wbs_required");
        var normalizedCode = NormalizeRequired(activityCode, "planning.activity_code_required");
        var normalizedNameAr = NormalizeOptional(nameAr);
        var normalizedNameEn = NormalizeOptional(nameEn);

        if (normalizedNameAr is null && normalizedNameEn is null)
            throw new DomainRuleViolation("planning.activity_name_required");

        if (type == ActivityType.Summary && workPackageId is not null)
            throw new DomainRuleViolation("planning.summary_cannot_have_work_package");

        if (type != ActivityType.Summary && workPackageId is null)
            throw new DomainRuleViolation("planning.work_package_required");

        if (type == ActivityType.Milestone && durationDays != 0)
            throw new DomainRuleViolation("planning.milestone_duration_invalid");

        if (type == ActivityType.Task && durationDays < 1)
            throw new DomainRuleViolation("planning.activity_duration_invalid");

        if (type == ActivityType.Summary && durationDays != 0)
            throw new DomainRuleViolation("planning.summary_duration_derived");

        if (plannedQuantity is < 0m)
            throw new DomainRuleViolation("planning.activity_quantity_invalid");

        if ((plannedQuantity is null) != string.IsNullOrWhiteSpace(unitCode))
            throw new DomainRuleViolation("planning.activity_quantity_unit_pair_required");

        if (plannedStart is { } start && plannedFinish is { } finish && finish < start)
            throw new DomainRuleViolation("planning.activity_dates_invalid");

        if (parentActivityId == id)
            throw new DomainRuleViolation("planning.activity_parent_invalid");

        return new Activity
        {
            Id = id,
            TenantId = tenantId,
            ScheduleId = scheduleId,
            ProjectId = projectId,
            WorkPackageId = workPackageId,
            ZoneId = zoneId,
            ParentActivityId = parentActivityId,
            WbsCode = normalizedWbs,
            ActivityCode = normalizedCode,
            NameAr = normalizedNameAr,
            NameEn = normalizedNameEn,
            Type = type,
            DurationDays = durationDays,
            PlannedQuantity = plannedQuantity,
            UnitCode = NormalizeOptional(unitCode),
            PlannedStart = plannedStart,
            PlannedFinish = plannedFinish,
            ResponsibleUserId = responsibleUserId
        };
    }

    public void Update(
        string? nameAr,
        string? nameEn,
        int durationDays,
        decimal? plannedQuantity,
        string? unitCode,
        DateOnly? plannedStart,
        DateOnly? plannedFinish,
        bool isPinned,
        Guid? responsibleUserId)
    {
        EnsureEditable();

        var normalizedNameAr = NormalizeOptional(nameAr);
        var normalizedNameEn = NormalizeOptional(nameEn);
        if (normalizedNameAr is null && normalizedNameEn is null)
            throw new DomainRuleViolation("planning.activity_name_required");

        if (Type == ActivityType.Task && durationDays < 1 ||
            Type == ActivityType.Milestone && durationDays != 0 ||
            Type == ActivityType.Summary && durationDays != 0)
            throw new DomainRuleViolation("planning.activity_duration_invalid");

        if (plannedQuantity is < 0m)
            throw new DomainRuleViolation("planning.activity_quantity_invalid");

        if ((plannedQuantity is null) != string.IsNullOrWhiteSpace(unitCode))
            throw new DomainRuleViolation("planning.activity_quantity_unit_pair_required");

        if (plannedStart is { } start && plannedFinish is { } finish && finish < start)
            throw new DomainRuleViolation("planning.activity_dates_invalid");

        NameAr = normalizedNameAr;
        NameEn = normalizedNameEn;
        DurationDays = durationDays;
        PlannedQuantity = plannedQuantity;
        UnitCode = NormalizeOptional(unitCode);
        PlannedStart = plannedStart;
        PlannedFinish = plannedFinish;
        IsPinned = isPinned;
        ResponsibleUserId = responsibleUserId;
        ClearCalculation();
    }

    public void ApplyCalculation(
        DateOnly earlyStart,
        DateOnly earlyFinish,
        DateOnly lateStart,
        DateOnly lateFinish,
        int totalFloatDays)
    {
        EarlyStart = earlyStart;
        EarlyFinish = earlyFinish;
        LateStart = lateStart;
        LateFinish = lateFinish;
        TotalFloatDays = totalFloatDays;
        IsCritical = totalFloatDays == 0;
    }

    public void SoftDelete()
    {
        EnsureEditable();
        IsDeleted = true;
        ClearCalculation();
    }

    private void EnsureEditable()
    {
        if (IsDeleted)
            throw new DomainRuleViolation("planning.activity_not_editable");
    }

    private void ClearCalculation()
    {
        EarlyStart = null;
        EarlyFinish = null;
        LateStart = null;
        LateFinish = null;
        TotalFloatDays = null;
        IsCritical = false;
    }

    private static string NormalizeRequired(string? value, string errorCode)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainRuleViolation(errorCode);

        return value.Trim();
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
