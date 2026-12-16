namespace Construction.Core.Contracts.Queries;

/// <summary>Working-day rules of a project. Core owns the calendar (BR-COR-09); other modules only read it.</summary>
public interface ICoreCalendar
{
    Task<ProjectCalendar> GetAsync(Guid projectId, CancellationToken ct = default);
}

public sealed record ProjectCalendar(IReadOnlySet<DayOfWeek> Weekend, IReadOnlySet<DateOnly> Holidays);
