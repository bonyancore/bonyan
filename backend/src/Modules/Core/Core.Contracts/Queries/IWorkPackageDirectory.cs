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
}

public sealed record WorkPackageReference(Guid Id, Guid ProjectId, string Status, string ProgressMethod);
