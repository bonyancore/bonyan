using Construction.Platform.Core.Domain.Identity;

namespace Construction.Platform.Core.Application.Identity;

/// <summary>
/// Effective scope result when evaluating a permission for a user.
/// </summary>
public enum EffectivePermissionScope
{
    None,
    Own,
    All
}

/// <summary>
/// Snapshot of a user's effective authorization state for a tenant.
/// </summary>
public sealed record EffectiveAuthorizationSnapshot(
    IReadOnlyCollection<string> RoleCodes,
    IReadOnlyDictionary<string, FieldScope> Permissions);

/// <summary>
/// Dynamic database-backed authorization context with double-key caching (BR-PLT-11).
/// </summary>
public interface IAuthorizationContext
{
    Task<bool> HasPermissionAsync(
        Guid tenantId,
        Guid userId,
        string permissionCode,
        CancellationToken cancellationToken = default);

    Task<bool> HasPermissionAsync(
        Guid tenantId,
        Guid userId,
        string permissionCode,
        Guid? projectId,
        CancellationToken cancellationToken = default) =>
        HasPermissionAsync(tenantId, userId, permissionCode, cancellationToken);

    Task<EffectivePermissionScope> GetPermissionScopeAsync(
        Guid tenantId,
        Guid userId,
        string permissionCode,
        CancellationToken cancellationToken = default);

    Task<EffectiveAuthorizationSnapshot> GetEffectiveAuthorizationAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<EffectiveAuthorizationSnapshot> GetEffectiveAuthorizationAsync(
        Guid tenantId,
        Guid userId,
        Guid? projectId,
        CancellationToken cancellationToken = default) =>
        GetEffectiveAuthorizationAsync(tenantId, userId, cancellationToken);

    void InvalidateTenantCache(Guid tenantId);
}
