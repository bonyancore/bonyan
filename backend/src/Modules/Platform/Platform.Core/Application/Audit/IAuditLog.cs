using System.Data.Common;

namespace Construction.Platform.Core.Application.Audit;

/// <summary>
/// One append-only, hash-chained audit row (spec 01 §4.6 / §6.4 / §7.5).
/// All new PLT-109 parameters are optional trailing parameters with defaults for 100% source compatibility
/// with existing PLT-107 / PLT-206 / PLT-207 callers.
/// </summary>
public sealed record AuditEntry(
    Guid TenantId,
    Guid? UserId,
    string EntityType,
    Guid? EntityId,
    string Action,
    string? Before = null,
    string? After = null,
    string? Reason = null,
    string? IpAddress = null,
    Guid? CorrelationId = null,
    string ModuleCode = "platform",
    Guid? ProjectId = null,
    string ActorType = "user",
    string[]? ChangedFields = null,
    string? UserAgent = null);

/// <summary>
/// Writes an audit row on the caller's connection and transaction, so an audited change and its
/// audit trail commit or roll back together.
/// </summary>
public interface IAuditLog
{
    Task WriteAsync(
        DbConnection connection,
        DbTransaction transaction,
        AuditEntry entry,
        CancellationToken cancellationToken = default);
}
