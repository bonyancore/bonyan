using Construction.Kernel;
using Construction.Reporting.Contracts.Dtos;

namespace Construction.Reporting.Core.Application;

public sealed record ExceptionFilter(
    Guid? ProjectId = null,
    string? State = null,
    string? Severity = null,
    string? Category = null,
    int? Limit = null);

public sealed record ApprovalBacklogFilter(
    Guid? ProjectId = null,
    string? RecordType = null,
    Guid? ApproverUserId = null,
    bool? IsOverdue = null,
    Guid? RequestedBy = null);

public interface IExceptionEngine
{
    Task EvaluateProjectAsync(Guid projectId, DateOnly asOf, CancellationToken ct = default);
}

public interface IExceptionService
{
    Task<Result<IReadOnlyList<ExceptionDto>>> ListAsync(
        ExceptionFilter filter,
        bool includeCost,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<ExceptionSummaryDto>>> GetSummaryAsync(
        Guid? projectId,
        bool includeCost,
        CancellationToken ct = default);

    Task<Result<ExceptionDto>> GetByIdAsync(
        Guid id,
        bool includeCost,
        CancellationToken ct = default);

    Task<Result<ExceptionDto>> AcknowledgeAsync(
        Guid id,
        Guid actorId,
        int? expectedRowVersion,
        bool includeCost,
        CancellationToken ct = default);

    Task<Result<ExceptionDto>> SnoozeAsync(
        Guid id,
        SnoozeExceptionRequest request,
        int? expectedRowVersion,
        bool includeCost,
        CancellationToken ct = default);

    Task<Result<ExceptionDto>> DismissAsync(
        Guid id,
        Guid actorId,
        DismissExceptionRequest request,
        int? expectedRowVersion,
        bool includeCost,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<ExceptionRuleDto>>> GetProjectRulesAsync(
        Guid projectId,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<ExceptionRuleDto>>> UpdateProjectRulesAsync(
        Guid projectId,
        UpdateProjectExceptionRulesRequest request,
        CancellationToken ct = default);

    Task<Result> SetTenantRuleAsync(
        string ruleCode,
        bool isEnabled,
        decimal threshold1,
        decimal? threshold2,
        Guid actorId,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<ApprovalBacklogRowDto>>> GetApprovalBacklogAsync(
        ApprovalBacklogFilter filter,
        Guid? viewerUserId,
        bool includeCost,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<BacklogSummaryRowDto>>> GetApprovalBacklogSummaryAsync(
        string? groupBy,
        Guid? projectId,
        Guid? viewerUserId,
        CancellationToken ct = default);
}
