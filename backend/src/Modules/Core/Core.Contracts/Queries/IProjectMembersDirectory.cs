namespace Construction.Core.Contracts.Queries;

/// <summary>One member of a project, as Platform stores it (Spec 02 §7.2 convenience proxy).</summary>
public sealed record ProjectMemberDto(
    Guid UserId,
    string? Email,
    string? FullNameAr,
    string? FullNameEn,
    IReadOnlyList<string> RoleCodes,
    bool? CanSeeCosts,
    DateOnly? EndedOn,
    bool IsActive);

/// <summary>Reads the project members that Platform owns, so Core can answer its own proxy route.</summary>
public interface IProjectMembersDirectory
{
    Task<IReadOnlyList<ProjectMemberDto>> ListAsync(
        Guid projectId, bool includeEnded = false, CancellationToken cancellationToken = default);
}
