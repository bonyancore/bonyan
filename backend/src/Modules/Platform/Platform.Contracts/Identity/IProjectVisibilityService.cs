namespace Construction.Platform.Contracts.Identity;

/// <summary>
/// Effective project visibility for a user within a tenant (BR-X-09 / BR-PLT-10).
/// </summary>
public sealed record ProjectVisibilityScope(
    bool ViewAll,
    IReadOnlySet<Guid> VisibleProjectIds)
{
    public bool CanAccess(Guid projectId) =>
        ViewAll || VisibleProjectIds.Contains(projectId);
}

/// <summary>
/// Shared read port exposing BR-X-09 project membership visibility to business modules without
/// referencing <c>Platform.Core</c>.
/// </summary>
public interface IProjectVisibilityService
{
    Task<ProjectVisibilityScope> GetVisibilityAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<bool> CanAccessProjectAsync(
        Guid tenantId,
        Guid userId,
        Guid projectId,
        CancellationToken cancellationToken = default);
}
