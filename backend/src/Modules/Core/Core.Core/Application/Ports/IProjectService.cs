using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

public interface IProjectService
{
    Task<Result<ProjectSummary>> CreateAsync(
        Guid actorId, CreateProjectRequest request,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> GetAsync(Guid id, CancellationToken ct = default);

    Task<Result<ProjectSummary>> ActivateAsync(
        Guid id, Guid actorId, ActivateProjectRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> HoldAsync(
        Guid id, Guid actorId, string reason,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> ResumeAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> BeginClosingAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> CloseAsync(
        Guid id, Guid actorId, DateOnly actualEndDate, string? reason,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> ReopenAsync(
        Guid id, Guid actorId, string reason,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> CancelAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);
}