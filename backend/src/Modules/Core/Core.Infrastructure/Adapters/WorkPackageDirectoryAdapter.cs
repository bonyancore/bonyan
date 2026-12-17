using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Adapters;

internal sealed class WorkPackageDirectoryAdapter(CoreDbContext db) : IWorkPackageDirectory
{
    public Task<bool> ExistsInProjectAsync(
        Guid projectId,
        Guid workPackageId,
        CancellationToken cancellationToken = default) =>
        db.WorkPackages
            .AsNoTracking()
            .AnyAsync(
                workPackage => workPackage.Id == workPackageId
                    && workPackage.ProjectId == projectId
                    && workPackage.Status != WorkPackageStatus.Archived,
                cancellationToken);

    public async Task<WorkPackageReference?> FindAsync(
        Guid projectId,
        Guid workPackageId,
        CancellationToken cancellationToken = default)
    {
        var workPackage = await db.WorkPackages.AsNoTracking()
            .SingleOrDefaultAsync(wp => wp.Id == workPackageId && wp.ProjectId == projectId, cancellationToken)
            .ConfigureAwait(false);
        return workPackage is null ? null : new WorkPackageReference(
            workPackage.Id, workPackage.ProjectId,
            workPackage.Status.ToDbValue(), workPackage.ProgressMethod.ToDbValue());
    }

    public async Task<IReadOnlyList<Guid>> ListActiveIdsByProjectAsync(
        Guid projectId,
        CancellationToken cancellationToken = default) =>
        await db.WorkPackages
            .AsNoTracking()
            .Where(wp => wp.ProjectId == projectId && wp.Status != WorkPackageStatus.Archived)
            .OrderBy(wp => wp.Code)
            .Select(wp => wp.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
