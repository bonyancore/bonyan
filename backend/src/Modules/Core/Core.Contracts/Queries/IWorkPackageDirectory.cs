namespace Construction.Core.Contracts.Queries;

/// <summary>Project-scoped lookup for work packages used by other modules.</summary>
public interface IWorkPackageDirectory
{
    Task<bool> ExistsInProjectAsync(
        Guid projectId,
        Guid workPackageId,
        CancellationToken cancellationToken = default);
}
