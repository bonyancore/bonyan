namespace Construction.Contracts.Contracts;

public interface IContractsPortfolioQuery
{
    Task<IReadOnlyList<ProjectContractsSummary>> GetPortfolioAsync(
        IReadOnlyCollection<Guid> projectIds,
        DateOnly asOf,
        CancellationToken ct = default);
}

public sealed record ProjectContractsSummary(
    Guid ProjectId,
    IReadOnlyDictionary<string, decimal> ContractValueByCurrency,
    int PendingApplications,
    int SubmittedApplications,
    IReadOnlyDictionary<string, decimal> RetentionHeldByCurrency);