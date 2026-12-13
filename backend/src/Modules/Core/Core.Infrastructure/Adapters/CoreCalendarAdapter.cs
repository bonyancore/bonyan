using Construction.Core.Contracts.Queries;

namespace Construction.Core.Infrastructure.Adapters;

/// <summary>
/// The BR-COR-09 default: Friday and Saturday are off. Company weekends, project overrides and holidays
/// are not stored yet; when they are, only this adapter changes.
/// </summary>
internal sealed class CoreCalendarAdapter : ICoreCalendar
{
    private static readonly ProjectCalendar Default = new(
        new HashSet<DayOfWeek> { DayOfWeek.Friday, DayOfWeek.Saturday },
        new HashSet<DateOnly>());

    public Task<ProjectCalendar> GetAsync(Guid projectId, CancellationToken ct = default) => Task.FromResult(Default);
}
