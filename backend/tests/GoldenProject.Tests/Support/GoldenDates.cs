namespace Construction.GoldenProject.Tests.Support;

/// <summary>
/// Builds a 20-working-day Sunday-Thursday window where <paramref name="today"/> (or the latest
/// working day on/before it) is working day 10 of 20 so planned progress is always 50%.
/// </summary>
public static class GoldenDates
{
    public static bool IsWorkingDay(DateOnly date) =>
        date.DayOfWeek is not (DayOfWeek.Friday or DayOfWeek.Saturday);

    public static (DateOnly Start, DateOnly Finish, DateOnly Day10) HalfwayTwentyWorkingDayWindow(DateOnly today)
    {
        var day10 = today;
        while (!IsWorkingDay(day10))
        {
            day10 = day10.AddDays(-1);
        }

        // Day 10 means 9 working days before day10, and 10 working days after day10.
        var start = ShiftWorkingDays(day10, -9);
        var finish = ShiftWorkingDays(day10, 10);
        return (start, finish, day10);
    }

    public static DateOnly ShiftWorkingDays(DateOnly date, int delta)
    {
        var step = delta >= 0 ? 1 : -1;
        var remaining = Math.Abs(delta);
        var current = date;
        while (remaining > 0)
        {
            current = current.AddDays(step);
            if (IsWorkingDay(current))
            {
                remaining--;
            }
        }

        return current;
    }
}
