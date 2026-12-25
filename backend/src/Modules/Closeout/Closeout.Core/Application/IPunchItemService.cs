using Construction.Closeout.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Closeout.Core.Application;

public interface IPunchItemService
{
    Task<Result<IReadOnlyList<PunchItemDto>>> ListAsync(
        Guid projectId,
        string? status = null,
        string? phase = null,
        CancellationToken cancellationToken = default);
    Task<Result<PunchItemDto>> GetAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Result<PunchItemDto>> RaiseAsync(Guid actorId, RaisePunchItemRequest request, CancellationToken cancellationToken = default);
    Task<Result<PunchItemDto>> CloseAsync(Guid actorId, Guid id, ClosePunchItemRequest request, CancellationToken cancellationToken = default);
}
