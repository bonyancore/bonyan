using Construction.Kernel;
using Construction.Planning.Contracts.Dtos;

namespace Construction.Planning.Core.Application.Baselines;

public interface IBaselineService
{
    Task<Result<IReadOnlyList<BaselineDto>>> ListAsync(Guid projectId, CancellationToken ct = default);
    Task<Result<BaselineDto>> GetAsync(Guid baselineId, bool includeActivities, CancellationToken ct = default);
    Task<Result<BaselineDto>> CreateAsync(Guid projectId, CreateBaselineRequest request, CancellationToken ct = default);
    Task<Result<BaselineDto>> RefreshAsync(Guid baselineId, uint? expectedRowVersion, CancellationToken ct = default);
    Task<Result<BaselineDto>> ApproveAsync(Guid actor, Guid baselineId, uint? expectedRowVersion, ApproveBaselineRequest request, CancellationToken ct = default);
    Task<Result<BaselineDto>> CancelAsync(Guid baselineId, uint? expectedRowVersion, CancellationToken ct = default);
    Task<Result<PlannedProgressDto>> GetPlannedProgressAsync(Guid projectId, DateOnly asOf, Guid? workPackageId, CancellationToken ct = default);
}
