namespace Construction.Cash.Contracts;

public interface ICashPortfolioQuery
{
    Task<IReadOnlyList<ProjectCashSummary>> GetPortfolioAsync(
        IReadOnlyCollection<Guid> projectIds,
        DateOnly asOf,
        CancellationToken ct = default);
}

public sealed record ProjectCashSummary(
    Guid ProjectId,
    decimal? Collected,
    decimal? Outstanding);