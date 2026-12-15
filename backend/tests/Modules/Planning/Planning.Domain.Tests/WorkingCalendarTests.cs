using Construction.Planning.Core.Domain.Schedules;
using Xunit;

namespace Construction.Planning.Domain.Tests;

public sealed class WorkingCalendarTests
{
    private static readonly Guid Project = Guid.NewGuid();
    private static readonly WorkingCalendar Calendar = new([DayOfWeek.Friday, DayOfWeek.Saturday], []);
    private static readonly DateOnly Thursday = new(2027, 1, 7);

    [Fact]
    public void Weekend_is_skipped_in_both_directions()
    {
        Assert.Equal(new DateOnly(2027, 1, 10), Calendar.NextWorkingDay(Project, Thursday.AddDays(1)));
        Assert.Equal(Thursday, Calendar.PreviousWorkingDay(Project, Thursday.AddDays(2)));
        Assert.Equal(new DateOnly(2027, 1, 10), Calendar.AddWorkingDays(Project, Thursday, 1));
        Assert.Equal(Thursday, Calendar.AddWorkingDays(Project, new DateOnly(2027, 1, 10), -1));
    }

    [Fact]
    public void Difference_counts_working_days_and_is_signed()
    {
        var monday = new DateOnly(2027, 1, 11);
        Assert.Equal(2, Calendar.DifferenceInWorkingDays(Project, Thursday, monday));
        Assert.Equal(-2, Calendar.DifferenceInWorkingDays(Project, monday, Thursday));
        Assert.Equal(0, Calendar.DifferenceInWorkingDays(Project, Thursday, Thursday));
    }

    [Fact]
    public void Calculation_spans_the_weekend()
    {
        var id = Guid.NewGuid();
        var result = ScheduleCalculator.Calculate(Project, Thursday,
            [new ScheduleActivityInput(id, ActivityType.Task, 2)], [], Calendar);

        Assert.Equal(new DateOnly(2027, 1, 10), result.ProjectFinish);
    }
}
