using Construction.Kernel;
using Construction.Planning.Core.Domain.Baselines;
using Construction.Planning.Core.Domain.Schedules;
using Xunit;

namespace Construction.Planning.Domain.Tests;

public sealed class PlannedProgressTests
{
    private static readonly WorkingCalendar Calendar = new([DayOfWeek.Friday, DayOfWeek.Saturday], []);
    private static readonly DateOnly Sunday = new(2027, 1, 3);
    private static readonly Guid WorkPackageA = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid WorkPackageB = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    // Twenty working days, Sunday 3 January to Thursday 28 January.
    private static PlannedActivity Task20(Guid workPackage, decimal weight = 20) =>
        new(workPackage, false, Sunday, new DateOnly(2027, 1, 28), 20, weight);

    [Fact]
    public void Activity_at_working_day_10_of_20_is_50_percent()
    {
        var day10 = Calendar.AddWorkingDays(Guid.Empty, Sunday, 9);
        Assert.Equal(50m, PlannedProgressCalculator.ActivityPct(Task20(WorkPackageA), day10, Calendar));
        Assert.Equal(0m, PlannedProgressCalculator.ActivityPct(Task20(WorkPackageA), Sunday.AddDays(-1), Calendar));
    }

    [Fact]
    public void Weekend_does_not_advance_progress()
    {
        var thursday = new DateOnly(2027, 1, 7);
        Assert.Equal(
            PlannedProgressCalculator.ActivityPct(Task20(WorkPackageA), thursday, Calendar),
            PlannedProgressCalculator.ActivityPct(Task20(WorkPackageA), thursday.AddDays(2), Calendar));
    }

    [Fact]
    public void Milestone_jumps_from_zero_to_hundred_on_its_day()
    {
        var milestone = new PlannedActivity(WorkPackageA, true, Sunday, Sunday, 0, 1);
        Assert.Equal(0m, PlannedProgressCalculator.ActivityPct(milestone, Sunday.AddDays(-1), Calendar));
        Assert.Equal(100m, PlannedProgressCalculator.ActivityPct(milestone, Sunday, Calendar));
    }

    [Fact]
    public void Weights_follow_the_progress_method()
    {
        Assert.Equal([100m, 300m], PlannedProgressCalculator.Weights("quantity", [(100, "m2", 5), (300, "m2", 5)]));
        Assert.Equal([5m, 15m], PlannedProgressCalculator.Weights("stage", [(null, null, 5), (null, null, 15)]));
        var mixed = Assert.Throws<DomainRuleViolation>(
            () => PlannedProgressCalculator.Weights("quantity", [(1, "m2", 1), (1, "m3", 1)]));
        Assert.Equal("planning.mixed_units_weight", mixed.Code);
    }

    [Fact]
    public void Interpolating_the_curve_matches_the_formula_on_every_day()
    {
        PlannedActivity[] rows =
        [
            Task20(WorkPackageA),
            new(WorkPackageA, false, new DateOnly(2027, 1, 12), new DateOnly(2027, 2, 1), 15, 7)
        ];
        var points = PlannedProgressCalculator.Curve(rows, null, Calendar).Points
            .Where(x => x.WorkPackageId == WorkPackageA).OrderBy(x => x.Date).ToArray();

        for (var day = points[0].Date; day <= points[^1].Date; day = day.AddDays(1))
        {
            var after = Array.FindIndex(points, x => x.Date >= day);
            var (left, right) = (points[Math.Max(0, after - 1)], points[after]);
            var interpolated = right.Date == day ? right.Pct : left.Pct + (right.Pct - left.Pct)
                * (day.DayNumber - left.Date.DayNumber) / (right.Date.DayNumber - left.Date.DayNumber);

            Assert.Equal((double)PlannedProgressCalculator.WorkPackagePct(rows, day, Calendar), (double)interpolated, 2);
        }
    }

    [Fact]
    public void Project_line_uses_budget_weights_and_falls_back_to_equal()
    {
        PlannedActivity[] rows = [Task20(WorkPackageA), new(WorkPackageB, false, new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 4), 5, 5)];
        var end = new DateOnly(2027, 1, 28);

        var equal = PlannedProgressCalculator.Curve(rows, null, Calendar);
        var budget = PlannedProgressCalculator.Curve(
            rows, new Dictionary<Guid, decimal> { [WorkPackageA] = 300, [WorkPackageB] = 100 }, Calendar);

        Assert.Equal("equal", equal.WeightBasis);
        Assert.Equal(50m, equal.Points.Single(x => x.WorkPackageId is null && x.Date == end).Pct);
        Assert.Equal("budget", budget.WeightBasis);
        Assert.Equal(75m, budget.Points.Single(x => x.WorkPackageId is null && x.Date == end).Pct);
        Assert.Equal(100m, budget.Points.Where(x => x.WorkPackageId is null).MaxBy(x => x.Date)!.Pct);
    }
}
