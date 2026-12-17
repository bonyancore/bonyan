using Construction.Kernel;
using Construction.Planning.Core.Domain.Schedules;

namespace Construction.Planning.Core.Domain.Baselines;

public sealed record PlannedActivity(
    Guid WorkPackageId, bool IsMilestone, DateOnly Start, DateOnly Finish, int DurationDays, decimal Weight);

public sealed record PlannedCurvePoint(Guid? WorkPackageId, DateOnly Date, decimal Pct);

public sealed record PlannedCurve(IReadOnlyList<PlannedCurvePoint> Points, string WeightBasis);

/// <summary>Planned percent from a baseline, linear per working day (BR-PLN-16..18, BR-PLN-31/32).</summary>
public static class PlannedProgressCalculator
{
    /// <summary>Raw activity weight inside its work package, by the package's progress method (BR-PLN-31).</summary>
    public static IReadOnlyList<decimal> Weights(
        string progressMethod, IReadOnlyList<(decimal? Quantity, string? UnitCode, int DurationDays)> activities)
    {
        if (progressMethod == "quantity")
        {
            if (activities.Select(x => x.UnitCode).Distinct(StringComparer.Ordinal).Count() > 1)
                throw new DomainRuleViolation("planning.mixed_units_weight");
            if (activities.All(x => x.Quantity is > 0))
                return [.. activities.Select(x => x.Quantity!.Value)];
        }

        var byDuration = activities.Select(x => (decimal)Math.Max(0, x.DurationDays)).ToArray();
        return byDuration.Sum() == 0 ? [.. activities.Select(_ => 1m)] : byDuration;
    }

    public static decimal ActivityPct(PlannedActivity activity, DateOnly asOf, WorkingCalendar calendar)
    {
        if (asOf < activity.Start)
            return 0m;
        if (activity.IsMilestone || activity.DurationDays <= 0)
            return 100m;

        var elapsed = calendar.DifferenceInWorkingDays(Guid.Empty, activity.Start, asOf)
            + (calendar.IsWorkingDay(activity.Start) ? 1 : 0);
        return Round(Math.Min(100m, elapsed * 100m / activity.DurationDays));
    }

    public static decimal WorkPackagePct(
        IReadOnlyCollection<PlannedActivity> activities, DateOnly asOf, WorkingCalendar calendar)
    {
        var total = activities.Sum(x => x.Weight);
        return total == 0 ? 0m : Round(activities.Sum(x => ActivityPct(x, asOf, calendar) * x.Weight) / total);
    }

    /// <summary>
    /// Points wherever the slope changes, so linear interpolation is exact (BR-PLN-18). The project line
    /// is weighted by approved budget when every package has one, otherwise equally (BR-PLN-32).
    /// </summary>
    public static PlannedCurve Curve(
        IReadOnlyCollection<PlannedActivity> activities,
        IReadOnlyDictionary<Guid, decimal>? budgetWeights,
        WorkingCalendar calendar)
    {
        if (activities.Count == 0)
            return new PlannedCurve([], "equal");

        var packages = activities.GroupBy(x => x.WorkPackageId).OrderBy(x => x.Key)
            .ToDictionary(x => x.Key, x => x.ToArray());
        var useBudget = budgetWeights is not null
            && packages.Keys.All(id => budgetWeights.TryGetValue(id, out var amount) && amount > 0);
        var weights = packages.Keys.ToDictionary(id => id, id => useBudget ? budgetWeights![id] : 1m);
        var totalWeight = weights.Values.Sum();

        var start = activities.Min(x => x.Start);
        var finish = activities.Max(x => x.Finish);
        var dates = new SortedSet<DateOnly> { start, finish };
        // Progress moves only on working days, so a straight line between two points is exact only when
        // the points sit where the slope changes: around every weekend or holiday and every activity.
        for (var day = start; day <= finish; day = day.AddDays(1))
        {
            var working = calendar.IsWorkingDay(day);
            var next = calendar.IsWorkingDay(day.AddDays(1));
            if (working != next || (working && !calendar.IsWorkingDay(day.AddDays(-1))))
                dates.Add(day);
        }

        foreach (var activity in activities)
        {
            if (activity.Start > start)
                dates.Add(activity.Start.AddDays(-1));
            dates.Add(activity.Start);
            dates.Add(activity.Finish);
        }

        var points = new List<PlannedCurvePoint>();
        foreach (var date in dates)
        {
            var project = 0m;
            foreach (var (id, rows) in packages)
            {
                var pct = WorkPackagePct(rows, date, calendar);
                points.Add(new PlannedCurvePoint(id, date, pct));
                project += pct * weights[id];
            }

            points.Add(new PlannedCurvePoint(null, date, Round(project / totalWeight)));
        }

        return new PlannedCurve(points, useBudget ? "budget" : "equal");
    }

    private static decimal Round(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);
}
