using Construction.Kernel;
using Construction.Platform.Contracts.Identity;

namespace Construction.Platform.Core.Application.Identity;

/// <summary>
/// Application service for tenant user listing and employee invitation lifecycle (Spec 01 §7.2, BR-PLT-08, PLT-111).
/// </summary>
public interface IUserManagementService
{
    Task<IReadOnlyList<UserListItemDto>> ListUsersAsync(
        Guid tenantId,
        string? status = null,
        string? roleCode = null,
        Guid? projectId = null,
        string? search = null,
        CancellationToken cancellationToken = default);

    Task<Result<UserProfileResponse>> InviteUserAsync(
        Guid tenantId,
        Guid actorId,
        InviteUserRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<UserProfileResponse>> ResendInvitationAsync(
        Guid tenantId,
        Guid actorId,
        Guid userId,
        CancellationToken cancellationToken = default);
}
