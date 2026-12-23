using Construction.Kernel;

namespace Construction.Platform.Contracts.Tasks;

/// <summary>Read side of the Platform Tasks inbox (PLT-220).</summary>
public interface ITaskQuery
{
    Task<TaskListResponse> ListAsync(
        Guid actorId,
        TaskListFilter filter,
        CancellationToken cancellationToken = default);

    Task<TaskSummaryDto?> GetAsync(
        Guid actorId,
        Guid taskId,
        CancellationToken cancellationToken = default);

    Task<Result<TaskCommentListResponse>> ListCommentsAsync(
        Guid actorId,
        Guid taskId,
        CancellationToken cancellationToken = default);
}
