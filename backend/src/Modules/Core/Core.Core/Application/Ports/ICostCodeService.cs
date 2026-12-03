using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

public interface ICostCodeService
{
    Task<Result<IReadOnlyList<CostCodeSummary>>> ListAsync(
        Guid? parentId = null,
        bool? isActive = null,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<CostCodeSummary>>> GetTreeAsync(CancellationToken ct = default);

    Task<Result<CostCodeSummary>> GetAsync(Guid id, CancellationToken ct = default);

    Task<Result<CostCodeSummary>> CreateAsync(
        Guid actorId,
        CreateCostCodeRequest request,
        CancellationToken ct = default);

    Task<Result<CostCodeSummary>> UpdateAsync(
        Guid id,
        Guid actorId,
        UpdateCostCodeRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<CostCodeSummary>> DeactivateAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<CostCodeSummary>> ReactivateAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);
}
