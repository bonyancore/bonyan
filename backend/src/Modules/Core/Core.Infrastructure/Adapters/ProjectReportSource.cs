using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Adapters;

internal sealed class ProjectReportSource(CoreDbContext db) : IProjectReportSource
{
    public async Task<ProjectReportInfo?> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        var project = await db.Projects.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == projectId, ct).ConfigureAwait(false);
        if (project is null)
            return null;

        var workPackages = await db.WorkPackages.AsNoTracking()
            .Where(wp => wp.ProjectId == projectId)
            .ToListAsync(ct).ConfigureAwait(false);

        return new ProjectReportInfo(
            project.Code, project.NameAr, project.Status.ToDbValue(), project.ContractCurrency,
            [.. workPackages.Select(wp => new WorkPackageReportInfo(
                wp.Id, wp.Code, wp.NameAr, wp.Status == WorkPackageStatus.Archived))]);
    }
}
