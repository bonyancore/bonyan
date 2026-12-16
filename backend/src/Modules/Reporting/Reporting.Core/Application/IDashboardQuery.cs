using Construction.Kernel;
using Construction.Reporting.Contracts.Dtos;

namespace Construction.Reporting.Core.Application;

public interface IDashboardQuery
{
    Task<Result<ProjectDashboardDto>> GetDashboardAsync(Guid projectId, bool includeCost, CancellationToken ct = default);

    Task<Result<IReadOnlyList<TradeScorecardRowDto>>> GetScorecardAsync(Guid projectId, bool includeCost, CancellationToken ct = default);

    Task<Result<KpiTrendsDto>> GetTrendsAsync(Guid projectId, bool includeCost, int weeks, CancellationToken ct = default);
}
