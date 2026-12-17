namespace Construction.Core.Contracts.Queries;

/// <summary>Project-scoped lookup for work packages used by other modules.</summary>
public interface IWorkPackageDirectory
{
    Task<bool> ExistsInProjectAsync(
        Guid projectId,
        Guid workPackageId,
        CancellationToken cancellationToken = default);

    /// <summary>Returns the current work-package facts needed for cross-module validation.</summary>
    Task<WorkPackageReference?> FindAsync(
        Guid projectId,
        Guid workPackageId,
        CancellationToken cancellationToken = default);

    /// <summary>Returns all active (non-archived) work-package IDs for one project in a single query.</summary>
    Task<IReadOnlyList<Guid>> ListActiveIdsByProjectAsync(
        Guid projectId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Guid>>(Array.Empty<Guid>());
}

public sealed record WorkPackageReference(Guid Id, Guid ProjectId, string Status, string ProgressMethod);
