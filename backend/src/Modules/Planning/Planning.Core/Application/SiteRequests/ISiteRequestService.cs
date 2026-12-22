using Construction.Kernel;
using Construction.Planning.Contracts.Dtos;

namespace Construction.Planning.Core.Application.SiteRequests;

public interface ISiteRequestService
{
    Task<Result<SiteRequestDto>> CreateAsync(Guid actor, CreateSiteRequestInput input, CancellationToken ct = default);
    Task<Result<SiteRequestDto>> GetAsync(Guid actor, Guid id, CancellationToken ct = default);
    Task<Result<IReadOnlyList<SiteRequestDto>>> ListAsync(Guid actor, Guid projectId, bool queue, CancellationToken ct = default);
    Task<Result<SiteRequestDto>> SubmitAsync(Guid actor, Guid id, uint? version, CancellationToken ct = default);
    Task<Result<SiteRequestDto>> ConfirmAsync(Guid actor, Guid id, uint? version, ConfirmSiteRequestInput input, CancellationToken ct = default);
    Task<Result<SiteRequestDto>> DecideAsync(Guid actor, Guid id, uint? version, string action, string reason, CancellationToken ct = default);
    Task<Result<SiteRequestDto>> CompleteAsync(Guid actor, Guid id, uint? version, CancellationToken ct = default);
}
