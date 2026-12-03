using Construction.Kernel;
using Construction.Platform.Contracts.Identity;

namespace Construction.Platform.Core.Application.Identity;

/// <summary>
/// Application service for managing project memberships (<c>platform.project_members</c>,
/// Spec 01 §4.3, §7.3, §8.2, BR-PLT-10/11/12/13).
/// </summary>
public interface IProjectMembershipService
{
    Task<IReadOnlyList<ProjectMemberResponse>> ListMembersAsync(
        Guid tenantId,
        Guid projectId,
        bool includeEnded = false,
        CancellationToken cancellationToken = default);

    Task<Result<ProjectMemberResponse>> AddMemberAsync(
        Guid tenantId,
        Guid projectId,
        Guid actorId,
        AddProjectMemberRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<ProjectMemberResponse>> UpdateMemberAsync(
        Guid tenantId,
        Guid projectId,
        Guid targetUserId,
        Guid actorId,
        UpdateProjectMemberRequest request,
        CancellationToken cancellationToken = default);

    Task<Result> EndMemberAsync(
        Guid tenantId,
        Guid projectId,
        Guid targetUserId,
        Guid actorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Idempotent creator seeding invoked on <c>core.project.created.v1</c> (Spec 01 §8.2).
    /// Upserts creator as <c>project_manager</c> on <c>(tenant_id, project_id, user_id)</c>.
    /// </summary>
    Task SeedProjectCreatorAsync(
        Guid tenantId,
        Guid projectId,
        Guid creatorUserId,
        CancellationToken cancellationToken = default);
}
