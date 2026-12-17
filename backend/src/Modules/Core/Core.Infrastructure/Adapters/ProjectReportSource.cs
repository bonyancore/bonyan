using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Core.Domain.Zones;
using Construction.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Adapters;

internal sealed class ProjectReportSource(CoreDbContext db) : IProjectReportSource
{
    public async Task<ProjectReportInfo?> GetAsync(Guid projectId, CancellationToken ct)
    {
        var project = await db.Projects.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == projectId, ct).ConfigureAwait(false);
        if (project is null)
            return null;

        var workPackages = await db.WorkPackages.AsNoTracking()
            .Where(wp => wp.ProjectId == projectId)
            .ToListAsync(ct).ConfigureAwait(false);

        var zones = await db.Zones.AsNoTracking()
            .Where(z => z.ProjectId == projectId)
            .ToListAsync(ct).ConfigureAwait(false);

        var costCodes = await db.CostCodes.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);

        var units = await db.Units.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);

        return new ProjectReportInfo(
            project.Code, project.NameAr, project.Status.ToDbValue(), project.ContractCurrency,
            [.. workPackages.Select(wp => new WorkPackageReportInfo(
                wp.Id, wp.Code, wp.NameAr, wp.Status == WorkPackageStatus.Archived, wp.ZoneId, wp.DefaultUnitCode))],
            [.. costCodes.Select(cc => new CostCodeReportInfo(cc.Id, cc.Code, cc.NameAr, cc.Category, cc.IsPostable))],
            [.. zones.Select(z => new ZoneReportInfo(z.Id, z.Code, z.NameAr, z.ZoneType.ToDbValue()))],
            [.. units.Select(u => u.Code)]);
    }
}
