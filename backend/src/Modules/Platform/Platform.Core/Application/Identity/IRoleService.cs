using Construction.Kernel;
using Construction.Platform.Contracts.Identity;

namespace Construction.Platform.Core.Application.Identity;

/// <summary>
/// Application service for RBAC role, permission, limit, and user-role management (Spec 01 §7.3).
/// </summary>
public interface IRoleService
{
    Task<IReadOnlyList<PermissionCatalogueItemDto>> GetPermissionsCatalogueAsync(
        string? moduleFilter,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RoleSummaryDto>> ListRolesAsync(
        Guid tenantId,
        string? kindFilter,
        string? audienceFilter,
        bool? isAssignableFilter,
        CancellationToken cancellationToken = default);

    Task<Result<RoleDetailDto>> GetRoleByIdAsync(
        Guid tenantId,
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<Result<RoleDetailDto>> CreateRoleAsync(
        Guid tenantId,
        Guid actorId,
        CreateRoleRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<RoleDetailDto>> UpdateRoleAsync(
        Guid tenantId,
        Guid actorId,
        Guid roleId,
        UpdateRoleRequest request,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteRoleAsync(
        Guid tenantId,
        Guid actorId,
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<RolePermissionDto>>> GetRolePermissionsAsync(
        Guid tenantId,
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<RolePermissionDto>>> SetRolePermissionsAsync(
        Guid tenantId,
        Guid actorId,
        Guid roleId,
        SetRolePermissionsRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<RoleLimitDto>>> GetRoleLimitsAsync(
        Guid tenantId,
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<RoleLimitDto>>> SetRoleLimitsAsync(
        Guid tenantId,
        Guid actorId,
        Guid roleId,
        SetRoleLimitsRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<UserRoleAssignmentDto>>> GetUserRolesAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<UserRoleAssignmentDto>>> AssignUserRolesAsync(
        Guid tenantId,
        Guid actorId,
        Guid targetUserId,
        AssignUserRolesRequest request,
        CancellationToken cancellationToken = default);
}
