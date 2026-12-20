namespace Construction.Cost.Contracts.Queries;

public interface ICostPortfolioQuery
{
    Task<IReadOnlyList<ProjectCostSummary>> GetPortfolioAsync(
        IReadOnlyCollection<Guid> projectIds,
        DateOnly asOf,
        CancellationToken ct = default);
}

public sealed record ProjectCostSummary(
    Guid ProjectId,
    decimal? Budget,
    decimal? Committed,
    decimal? Accrued,
    decimal? Invoiced,
    decimal? Paid);