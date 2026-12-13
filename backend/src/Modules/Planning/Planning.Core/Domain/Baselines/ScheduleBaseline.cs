using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Planning.Core.Domain.Baselines;

public static class BaselineStatus
{
    public const string Draft = "draft";
    public const string Approved = "approved";
    public const string Superseded = "superseded";
    public const string Cancelled = "cancelled";
}

/// <summary>A frozen copy of the working schedule that progress is judged against (BR-PLN-13..15).</summary>
public sealed class ScheduleBaseline : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private static readonly string[] ReasonCategories =
        ["client_instruction", "variation_time_impact", "design_change", "site_conditions", "recovery", "other"];

    private readonly List<BaselineActivity> _activities = [];
    private readonly List<BaselineCurvePoint> _curve = [];

    private ScheduleBaseline() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ScheduleId { get; private set; }
    public Guid ProjectId { get; private set; }
    public string BaselineNo { get; private set; } = default!;
    public string Name { get; private set; } = default!;
    public int Version { get; private set; }
    public Guid? SupersedesId { get; private set; }
    public bool IsCurrent { get; private set; }
    public string Status { get; private set; } = default!;
    public string? ChangeReason { get; private set; }
    public string? ReasonCategory { get; private set; }
    public string? WeightBasis { get; private set; }
    public DateTime? ApprovedAt { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public IReadOnlyCollection<BaselineActivity> Activities => _activities;
    public IReadOnlyCollection<BaselineCurvePoint> Curve => _curve;

    public static ScheduleBaseline CreateDraft(
        Guid id, TenantId tenantId, Guid scheduleId, Guid projectId, string baselineNo, string name,
        int version, Guid? supersedesId, string? changeReason, string? reasonCategory)
    {
        tenantId.EnsureValid();
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > 200)
            throw new DomainRuleViolation("planning.baseline_name_required");
        if (reasonCategory is not null && !ReasonCategories.Contains(reasonCategory, StringComparer.Ordinal))
            throw new DomainRuleViolation("planning.baseline_reason_category_invalid");

        return new ScheduleBaseline
        {
            Id = id,
            TenantId = tenantId,
            ScheduleId = scheduleId,
            ProjectId = projectId,
            BaselineNo = baselineNo,
            Name = trimmed,
            Version = version,
            SupersedesId = supersedesId,
            Status = BaselineStatus.Draft,
            ChangeReason = Normalize(changeReason),
            ReasonCategory = reasonCategory
        };
    }

    public void ReplaceActivities(IEnumerable<BaselineActivity> activities)
    {
        EnsureDraft();
        _activities.Clear();
        _activities.AddRange(activities);
    }

    public void Approve(
        Guid approvedBy, DateTime approvedAt, string? changeReason, string weightBasis,
        IEnumerable<BaselineCurvePoint> curve)
    {
        EnsureDraft();
        var reason = Normalize(changeReason) ?? ChangeReason;
        if (Version > 1 && (reason is null || reason.Length < 10))
            throw new DomainRuleViolation("planning.baseline_reason_required");

        ChangeReason = reason;
        WeightBasis = weightBasis;
        ApprovedBy = approvedBy;
        ApprovedAt = approvedAt;
        Status = BaselineStatus.Approved;
        IsCurrent = true;
        _curve.AddRange(curve);
    }

    public void Supersede()
    {
        if (Status != BaselineStatus.Approved)
            throw new DomainRuleViolation("planning.baseline_not_approved");
        Status = BaselineStatus.Superseded;
        IsCurrent = false;
    }

    public void Cancel()
    {
        EnsureDraft();
        Status = BaselineStatus.Cancelled;
    }

    public void EnsureDraft()
    {
        if (Status != BaselineStatus.Draft)
            throw new DomainRuleViolation("planning.baseline_not_draft");
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class BaselineActivity : ITenantScopedEntity
{
    public Guid Id { get; init; }
    public TenantId TenantId { get; set; }
    public Guid BaselineId { get; init; }
    public Guid ActivityId { get; init; }
    public string ActivityCode { get; init; } = default!;
    public string WbsCode { get; init; } = default!;
    public string? NameAr { get; init; }
    public string? NameEn { get; init; }
    public string ActivityType { get; init; } = default!;
    public Guid? WorkPackageId { get; init; }
    public Guid? ZoneId { get; init; }
    public DateOnly? PlannedStart { get; init; }
    public DateOnly? PlannedFinish { get; init; }
    public int DurationDays { get; init; }
    public decimal? PlannedQuantity { get; init; }
    public string? UnitCode { get; init; }
    public decimal Weight { get; set; }
    public int? TotalFloatDays { get; init; }
    public bool IsCritical { get; init; }
}

/// <summary>One point of the planned curve; a null work package is the project line.</summary>
public sealed class BaselineCurvePoint : ITenantScopedEntity
{
    public Guid Id { get; init; }
    public TenantId TenantId { get; set; }
    public Guid BaselineId { get; init; }
    public Guid ProjectId { get; init; }
    public Guid? WorkPackageId { get; init; }
    public DateOnly PointDate { get; init; }
    public decimal PlannedPct { get; init; }
}
