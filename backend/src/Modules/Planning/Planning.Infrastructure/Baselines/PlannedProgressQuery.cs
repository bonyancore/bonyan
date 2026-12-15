using Construction.Core.Contracts.Queries;
using Construction.Planning.Contracts;
using Construction.Planning.Core.Domain.Baselines;
using Construction.Planning.Core.Domain.Schedules;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Planning.Infrastructure.Baselines;

/// <summary>Computes from the frozen activities, so a date between two curve points is exact.</summary>
internal sealed class PlannedProgressQuery(PlanningDbContext db, ICoreCalendar calendars) : IPlannedProgressQuery
{
    public async Task<decimal?> GetPlannedPercentAsync(
        Guid projectId, DateOnly asOf, Guid? workPackageId = null, CancellationToken cancellationToken = default)
    {
        var baseline = await db.Baselines.AsNoTracking().Include(x => x.Activities)
            .SingleOrDefaultAsync(x => x.ProjectId == projectId && x.IsCurrent, cancellationToken).ConfigureAwait(false);
        if (baseline is null)
            return null;

        if (workPackageId is Guid wp)
        {
            var projectCalendar = await calendars.GetAsync(projectId, cancellationToken).ConfigureAwait(false);
            var rows = baseline.Activities.Where(x => x.WorkPackageId == wp && x.ActivityType != "summary")
                .Select(ToPlanned).ToArray();
            return rows.Length == 0 ? null : PlannedProgressCalculator.WorkPackagePct(
                rows, asOf, new WorkingCalendar(projectCalendar.Weekend, projectCalendar.Holidays));
        }

        // The project line keeps the weights frozen at approval: interpolate the stored curve (BR-PLN-18).
        var points = await db.BaselineCurvePoints.AsNoTracking()
            .Where(x => x.BaselineId == baseline.Id && x.WorkPackageId == null)
            .OrderBy(x => x.PointDate).ToListAsync(cancellationToken).ConfigureAwait(false);
        return Interpolate(points, asOf);
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> GetWorkPackagePercentsAsync(
        Guid projectId, DateOnly asOf, CancellationToken cancellationToken = default)
    {
        var baseline = await db.Baselines.AsNoTracking().Include(x => x.Activities)
            .SingleOrDefaultAsync(x => x.ProjectId == projectId && x.IsCurrent, cancellationToken).ConfigureAwait(false);
        if (baseline is null)
            return new Dictionary<Guid, decimal>();

        var projectCalendar = await calendars.GetAsync(projectId, cancellationToken).ConfigureAwait(false);
        var calendar = new WorkingCalendar(projectCalendar.Weekend, projectCalendar.Holidays);
        return baseline.Activities.Where(x => x.WorkPackageId is not null && x.ActivityType != "summary")
            .GroupBy(x => x.WorkPackageId!.Value)
            .ToDictionary(x => x.Key, x => PlannedProgressCalculator.WorkPackagePct([.. x.Select(ToPlanned)], asOf, calendar));
    }

    public async Task<BaselineCurveDto?> GetCurveAsync(Guid baselineId, CancellationToken cancellationToken = default)
    {
        var points = await db.BaselineCurvePoints.AsNoTracking().Where(x => x.BaselineId == baselineId)
            .OrderBy(x => x.WorkPackageId).ThenBy(x => x.PointDate)
            .Select(x => new PlannedPointDto(x.WorkPackageId, x.PointDate, x.PlannedPct))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return points.Count == 0 ? null : new BaselineCurveDto(baselineId, points);
    }

    internal static PlannedActivity ToPlanned(BaselineActivity x) => new(
        x.WorkPackageId!.Value, x.ActivityType == "milestone", x.PlannedStart!.Value, x.PlannedFinish!.Value,
        x.DurationDays, x.Weight);

    private static decimal? Interpolate(List<BaselineCurvePoint> points, DateOnly asOf)
    {
        if (points.Count == 0)
            return null;
        if (asOf < points[0].PointDate)
            return 0m;

        var next = points.FindIndex(x => x.PointDate > asOf);
        if (next < 0)
            return points[^1].PlannedPct;

        var (from, to) = (points[next - 1], points[next]);
        var fraction = (decimal)(asOf.DayNumber - from.PointDate.DayNumber) / (to.PointDate.DayNumber - from.PointDate.DayNumber);
        return decimal.Round(from.PlannedPct + (to.PlannedPct - from.PlannedPct) * fraction, 4, MidpointRounding.AwayFromZero);
    }
}
