namespace Construction.Core.Contracts.Queries;

/// <summary>Working-day rules of a project. Core owns the calendar (BR-COR-09); other modules only read it.</summary>
public interface ICoreCalendar
{
    Task<ProjectCalendar> GetAsync(Guid projectId, CancellationToken ct = default);

    async Task<bool> IsWorkingDayAsync(Guid projectId, DateOnly date, CancellationToken ct = default)
    {
        var cal = await GetAsync(projectId, ct).ConfigureAwait(false);
        return cal.IsWorkingDay(date);
    }
}

public sealed record ProjectCalendar(
    IReadOnlySet<DayOfWeek> Weekend,
    IReadOnlySet<DateOnly> Holidays,
    IReadOnlySet<DateOnly>? WorkingDayOverrides = null)
{
    public bool IsWorkingDay(DateOnly date)
    {
        if (Holidays.Contains(date))
        {
            return false;
        }

        if (WorkingDayOverrides is not null && WorkingDayOverrides.Contains(date))
        {
            return true;
        }

        return !Weekend.Contains(date.DayOfWeek);
    }
}
