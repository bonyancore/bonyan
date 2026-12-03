namespace Construction.Platform.Contracts.Audit;

/// <summary>
/// Pluggable record-level read authorization check for <c>GET /api/v1/platform/audit/records/{entityType}/{entityId}</c>
/// (Spec 01 §6.4 BR-PLT-36 &amp; §7.5). Unregistered entity types fail closed (<c>false</c> -&gt; HTTP 403).
/// </summary>
public interface IAuditRecordAccessChecker
{
    bool CanHandle(string entityType);

    Task<bool> CanReadRecordAsync(
        Guid tenantId,
        Guid actorUserId,
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken = default);
}

