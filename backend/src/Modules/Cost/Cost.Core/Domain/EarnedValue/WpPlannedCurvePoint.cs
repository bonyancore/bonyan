using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.EarnedValue;

/// <summary>
/// Cost's copy of one point of a Planning baseline curve (BR-CST-31). Older baselines are kept with
/// <see cref="IsCurrent"/> false, so a past figure can still be explained.
/// </summary>
public sealed class WpPlannedCurvePoint : ITenantScopedEntity
{
    private WpPlannedCurvePoint() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid WorkPackageId { get; private set; }
    public Guid BaselineId { get; private set; }
    public int BaselineVersion { get; private set; }
    public DateOnly PointDate { get; private set; }
    public decimal PlannedPct { get; private set; }
    public bool IsCurrent { get; private set; }

    public static WpPlannedCurvePoint Create(
        Guid id, TenantId tenantId, Guid projectId, Guid workPackageId, Guid baselineId, int baselineVersion,
        DateOnly pointDate, decimal plannedPct, bool isCurrent)
    {
        tenantId.EnsureValid();
        ArgumentOutOfRangeException.ThrowIfLessThan(plannedPct, 0m);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(plannedPct, 100m);

        return new WpPlannedCurvePoint
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            WorkPackageId = workPackageId,
            BaselineId = baselineId,
            BaselineVersion = baselineVersion,
            PointDate = pointDate,
            PlannedPct = plannedPct,
            IsCurrent = isCurrent
        };
    }

    public void Retire() => IsCurrent = false;

    /// <summary>Linear between points; 0 before the first and flat after the last (BR-PLN-18).</summary>
    public static decimal? At(IEnumerable<WpPlannedCurvePoint> workPackagePoints, DateOnly date)
    {
        var points = workPackagePoints.OrderBy(x => x.PointDate)
            .Select(x => new PlannedCurvePoint(x.PointDate, x.PlannedPct)).ToArray();
        if (points.Length == 0)
            return null;
        if (date < points[0].AsOfDate)
            return 0m;
        return date >= points[^1].AsOfDate
            ? points[^1].PlannedPercent
            : decimal.Round(EarnedValueCalculator.PlannedPercentAt(points, date), 4, MidpointRounding.AwayFromZero);
    }
}
