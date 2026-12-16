namespace Construction.Platform.Contracts;

/// <summary>
/// Number of approval instances that were pending for a project at each date.
/// An empty list means the project has no approval records yet.
/// </summary>
public interface IApprovalTrendQuery
{
    Task<IReadOnlyList<int>> GetOpenCountsAsync(
        Guid projectId, IReadOnlyList<DateOnly> asOfDates, CancellationToken ct = default);
}
