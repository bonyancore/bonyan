using Construction.Kernel;
using Construction.Planning.Contracts.Dtos;

namespace Construction.Planning.Core.Application.Progress;

public interface IWorkPackageStageService
{
    Task<Result<IReadOnlyList<WorkPackageStageDto>>> GetAsync(Guid projectId, Guid workPackageId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<WorkPackageStageDto>>> ConfigureAsync(Guid projectId, Guid workPackageId,
        ConfigureWorkPackageStagesInput input, CancellationToken ct = default);
}
