namespace Construction.Cost.Contracts.Queries;

/// <summary>
/// Weekly history of the money position of a project, for dashboards and sparklines.
/// An empty list means the source has no entries yet.
/// </summary>
public interface ICostTrendQuery
{
    Task<CostTrendSeries> GetAsync(
        Guid projectId, IReadOnlyList<DateOnly> asOfDates, CancellationToken cancellationToken = default);
}

public sealed record CostTrendSeries(
    IReadOnlyList<decimal> Committed,
    IReadOnlyList<decimal> Paid);
