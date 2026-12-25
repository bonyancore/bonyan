using Construction.Contracts.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Contracts.Core.Application;

public interface IVariationService
{
    Task<Result<VariationOrderListResponse>> ListAllAsync(
        Guid actorId,
        Guid? projectId,
        string? status,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<VariationOrderListResponse>> ListAsync(
        Guid actorId,
        Guid contractId,
        string? status,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<VariationOrderDto>> GetAsync(
        Guid actorId,
        Guid id,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<VariationOrderDto>> CreateAsync(
        Guid actorId,
        Guid contractId,
        CreateVariationOrderRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<VariationOrderDto>> UpdateAsync(
        Guid actorId,
        Guid id,
        UpdateVariationOrderRequest request,
        uint expectedRowVersion,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<VariationOrderDto>> SubmitAsync(
        Guid actorId,
        Guid id,
        uint expectedRowVersion,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<VariationOrderDto>> ApproveAsync(
        Guid actorId,
        Guid id,
        ApproveVariationOrderRequest request,
        uint expectedRowVersion,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<VariationOrderDto>> RejectAsync(
        Guid actorId,
        Guid id,
        RejectVariationOrderRequest request,
        uint expectedRowVersion,
        bool includeAmounts,
        CancellationToken ct = default);
}
