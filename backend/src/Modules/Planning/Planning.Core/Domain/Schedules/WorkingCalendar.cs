using Construction.Kernel;
using Construction.Planning.Core.Application.Ports;

namespace Construction.Planning.Core.Domain.Schedules;

/// <summary>Working-day arithmetic over one project's calendar, loaded from Core before a calculation.</summary>
public sealed class WorkingCalendar : IWorkingCalendar
{
    private readonly HashSet<DayOfWeek> _weekend;
    private readonly HashSet<DateOnly> _holidays;

    public WorkingCalendar(IEnumerable<DayOfWeek> weekend, IEnumerable<DateOnly> holidays)
    {
        _weekend = [.. weekend];
        _holidays = [.. holidays];
        if (_weekend.Count >= 7)
            throw new DomainRuleViolation("planning.calendar_has_no_working_day");
    }

    public DateOnly NextWorkingDay(Guid projectId, DateOnly date)
    {
        while (!IsWorkingDay(date))
            date = date.AddDays(1);
        return date;
    }

    public DateOnly PreviousWorkingDay(Guid projectId, DateOnly date)
    {
        while (!IsWorkingDay(date))
            date = date.AddDays(-1);
        return date;
    }

    public DateOnly AddWorkingDays(Guid projectId, DateOnly date, int offset)
    {
        if (offset == 0)
            return NextWorkingDay(projectId, date);

        var step = Math.Sign(offset);
        for (var remaining = Math.Abs(offset); remaining > 0;)
        {
            date = date.AddDays(step);
            if (IsWorkingDay(date))
                remaining--;
        }

        return date;
    }

    /// <summary>Working days after <paramref name="from"/> up to and including <paramref name="to"/>; negative when backwards.</summary>
    public int DifferenceInWorkingDays(Guid projectId, DateOnly from, DateOnly to)
    {
        if (to < from)
            return -DifferenceInWorkingDays(projectId, to, from);

        var count = 0;
        for (var day = from.AddDays(1); day <= to; day = day.AddDays(1))
        {
            if (IsWorkingDay(day))
                count++;
        }

        return count;
    }

    public bool IsWorkingDay(DateOnly date) => !_weekend.Contains(date.DayOfWeek) && !_holidays.Contains(date);
}
