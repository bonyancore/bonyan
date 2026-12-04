using System.Data.Common;

namespace Construction.Kernel.Audit;

/// <summary>
/// Persistence-level audit record produced by EF Core interceptors without referencing Platform modules.
/// </summary>
public sealed record AuditTrailRecord(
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
/// Zero-module persistence sink for writing append-only, hash-chained audit rows on the caller's
/// active <see cref="DbConnection"/> and <see cref="DbTransaction"/>.
/// </summary>
public interface IAuditTrailWriter
{
    Task WriteAsync(
        DbConnection connection,
        DbTransaction transaction,
        AuditTrailRecord record,
        CancellationToken cancellationToken = default);
}

