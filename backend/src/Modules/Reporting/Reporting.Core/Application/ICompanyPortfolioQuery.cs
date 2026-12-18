using Construction.Kernel;
using Construction.Reporting.Contracts.Dtos;

namespace Construction.Reporting.Core.Application;

public sealed record CompanyPortfolioRequest(
    string? Period,
    DateOnly? From,
    DateOnly? To,
    string? ProjectStatus,
    string? Search,
    int? Page,
    int? PageSize,
    string? SortBy,
    string? SortDirection,
    bool IncludeCost);

public interface ICompanyPortfolioQuery
{
    Task<Result<CompanyPortfolioDto>> GetAsync(CompanyPortfolioRequest request, CancellationToken ct = default);
}