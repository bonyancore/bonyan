using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

public interface IWorkPackageService
{
    Task<Result<WorkPackageSummary>> CreateAsync(
        Guid actorId, CreateWorkPackageRequest request,
        CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> GetAsync(Guid id, CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> ActivateAsync(Guid id, CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> HoldAsync(
        Guid id, string reason, CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> ResumeAsync(Guid id, CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> CompleteAsync(Guid id, CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> ReopenAsync(Guid id, CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> ArchiveAsync(Guid id, CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> UnarchiveAsync(Guid id, CancellationToken ct = default);
}