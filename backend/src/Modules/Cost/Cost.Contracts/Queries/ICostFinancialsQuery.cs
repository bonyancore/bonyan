using Construction.Cost.Contracts.Dtos;

namespace Construction.Cost.Contracts.Queries;

/// <summary>Read model for work package and cost code financial views (Phase 6 Task 6.2).</summary>
public interface ICostFinancialsQuery
{
    Task<CostFinancialsView> GetAsync(
        Guid projectId,
        DateOnly? statusDate,
        bool byCostCode,
        CancellationToken cancellationToken = default);
}
