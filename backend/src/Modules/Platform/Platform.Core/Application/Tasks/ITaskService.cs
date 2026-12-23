using Construction.Kernel;
using Construction.Platform.Contracts.Tasks;

namespace Construction.Platform.Core.Application.Tasks;

/// <summary>Platform Tasks application service (PLT-220).</summary>
public interface ITaskService : ITaskQuery
{
    Task<Result<TaskSummaryDto>> CreateAsync(
        Guid actorId,
        CreateTaskRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<TaskSummaryDto>> StartAsync(
        Guid taskId,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result<TaskSummaryDto>> CompleteAsync(
        Guid taskId,
        string? note,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result<TaskSummaryDto>> SnoozeAsync(
        Guid taskId,
        DateTimeOffset snoozedUntil,
        string? reason,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result<TaskSummaryDto>> ReassignAsync(
        Guid taskId,
        Guid assigneeId,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result<TaskSummaryDto>> CancelAsync(
        Guid taskId,
        string? reason,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result<TaskSummaryDto>> ResumeAsync(
        Guid taskId,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result<TaskCommentDto>> CreateCommentAsync(
        Guid taskId,
        CreateTaskCommentRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result<TaskCommentDto>> EditCommentAsync(
        Guid taskId,
        Guid commentId,
        UpdateTaskCommentRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteCommentAsync(
        Guid taskId,
        Guid commentId,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<int> ReleaseSnoozedAsync(Guid tenantId, CancellationToken cancellationToken = default);

    Task<bool> ProjectApprovalTaskAsync(
        Guid tenantId,
        Guid approvalInstanceId,
        string recordType,
        Guid recordId,
        string recordNumber,
        Guid approverId,
        Guid? projectId,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<int> ResolveApprovalTasksAsync(
        Guid tenantId,
        Guid approvalInstanceId,
        string recordType,
        Guid recordId,
        string outcome,
        Guid? actorId,
        CancellationToken cancellationToken = default);
}
