namespace Construction.Core.Contracts.Queries;

/// <summary>Test-only work-package directory scoped to the tenant supplied by the test fixture.</summary>
public sealed class InMemoryWorkPackageDirectory : IWorkPackageDirectory
{
    private readonly Dictionary<(Guid ProjectId, Guid WorkPackageId), WorkPackageReference> _references = [];

    public void Add(WorkPackageReference reference) =>
        _references[(reference.ProjectId, reference.Id)] = reference;

    public Task<WorkPackageReference?> FindAsync(Guid projectId, Guid workPackageId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_references.GetValueOrDefault((projectId, workPackageId)));
    }

    public Task<bool> ExistsInProjectAsync(Guid projectId, Guid workPackageId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var found = _references.GetValueOrDefault((projectId, workPackageId));
        return Task.FromResult(found is not null && found.Status != "archived");
    }
}
