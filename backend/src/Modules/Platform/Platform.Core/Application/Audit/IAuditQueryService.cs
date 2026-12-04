using Construction.Platform.Contracts.Audit;

namespace Construction.Platform.Core.Application.Audit;

/// <summary>
/// Read-only query and cryptographic hash-chain verification service for <c>platform.audit_log</c> (Spec 01 §7.5).
/// </summary>
public interface IAuditQueryService
{
    Task<AuditSearchPageDto> SearchAsync(
        Guid tenantId,
        AuditSearchFilter filter,
        CancellationToken cancellationToken = default);

    Task<AuditSearchPageDto> GetRecordHistoryAsync(
        Guid tenantId,
        string entityType,
        Guid entityId,
        DateTimeOffset? cursorAt,
        Guid? cursorId,
        int limit,
        CancellationToken cancellationToken = default);

    Task<AuditChainVerifyResultDto> VerifyChainAsync(
        Guid tenantId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Fail-closed evaluator that dispatches to registered <see cref="IAuditRecordAccessChecker"/> implementations.
/// Returns <c>false</c> for any unregistered <c>entityType</c>.
/// </summary>
public interface IAuditRecordAccessEvaluator
{
    Task<bool> CanReadRecordAsync(
        Guid tenantId,
        Guid actorUserId,
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken = default);
}
