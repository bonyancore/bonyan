using System.Data.Common;

namespace Construction.Platform.Contracts.Audit;

/// <summary>
/// Cross-module request to append one hash-chained audit row on the caller's active transaction (PLT-109).
/// </summary>
public sealed record AuditWriteRequest(
    Guid TenantId,
    Guid? UserId,
    string ModuleCode,
    string EntityType,
    Guid? EntityId,
    string Action,
    string? Before = null,
    string? After = null,
    string? Reason = null,
    string? IpAddress = null,
    Guid? CorrelationId = null,
    Guid? ProjectId = null,
    string ActorType = "user",
    string[]? ChangedFields = null,
    string? UserAgent = null);

/// <summary>
/// Public cross-module audit writer contract exposed via <c>Platform.Contracts</c>.
/// </summary>
public interface IAuditWriter
{
    Task WriteAsync(
        DbConnection connection,
        DbTransaction transaction,
        AuditWriteRequest request,
        CancellationToken cancellationToken = default);
}

