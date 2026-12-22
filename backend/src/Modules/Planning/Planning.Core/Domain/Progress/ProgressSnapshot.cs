using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Planning.Core.Domain.Progress;

/// <summary>Daily planned, reported and verified progress per project for the S-curve.</summary>
public sealed class ProgressSnapshot : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private ProgressSnapshot() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public DateOnly SnapshotDate { get; private set; }
    public decimal? PlannedPct { get; private set; }
    public decimal ReportedPct { get; private set; }
    public decimal VerifiedPct { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static ProgressSnapshot Create(Guid id, TenantId tenantId, Guid projectId, DateOnly snapshotDate,
        decimal? plannedPct, decimal reportedPct, decimal verifiedPct)
    {
        tenantId.EnsureValid();
        if (id == Guid.Empty || projectId == Guid.Empty || snapshotDate == default)
            throw new DomainRuleViolation("planning.progress_snapshot_invalid");
        ValidatePercents(plannedPct, reportedPct, verifiedPct);
        return new ProgressSnapshot
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            SnapshotDate = snapshotDate,
            PlannedPct = plannedPct,
            ReportedPct = reportedPct,
            VerifiedPct = verifiedPct
        };
    }

    public void Update(decimal? plannedPct, decimal reportedPct, decimal verifiedPct)
    {
        ValidatePercents(plannedPct, reportedPct, verifiedPct);
        PlannedPct = plannedPct;
        ReportedPct = reportedPct;
        VerifiedPct = verifiedPct;
    }

    private static void ValidatePercents(decimal? plannedPct, decimal reportedPct, decimal verifiedPct)
    {
        if (plannedPct is < 0m or > 100m || reportedPct is < 0m or > 100m || verifiedPct is < 0m or > 100m ||
            decimal.Round(reportedPct, 4) != reportedPct || decimal.Round(verifiedPct, 4) != verifiedPct ||
            (plannedPct is { } planned && decimal.Round(planned, 4) != planned))
            throw new DomainRuleViolation("planning.progress_snapshot_invalid");
    }
}
