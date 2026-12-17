using Construction.Contracts.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Contracts.Core.Application;

public interface IBoqService
{
    Task<Result<IReadOnlyList<BoqItemDto>>> ListFlatAsync(
        Guid actorId,
        Guid contractId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<BoqTreeNodeDto>>> ListTreeAsync(
        Guid actorId,
        Guid contractId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<BoqMappingGapsDto>> GetMappingGapsAsync(
        Guid actorId,
        Guid contractId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<BoqItemDto>> CreateItemAsync(
        Guid contractId,
        Guid actorId,
        CreateBoqItemRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<BoqItemDto>> UpdateItemAsync(
        Guid contractId,
        Guid itemId,
        Guid actorId,
        UpdateBoqItemRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result> DeleteItemAsync(
        Guid contractId,
        Guid itemId,
        Guid actorId,
        CancellationToken ct = default);
}
