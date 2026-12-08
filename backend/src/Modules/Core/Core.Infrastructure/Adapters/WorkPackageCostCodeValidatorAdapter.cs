using Construction.Core.Contracts;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Adapters;

internal sealed class WorkPackageCostCodeValidatorAdapter(CoreDbContext db) : IWorkPackageCostCodeValidator
{
    public async Task<WorkPackageValidation> ValidateAsync(
        Guid projectId, Guid workPackageId, Guid costCodeId, CancellationToken ct = default)
    {
        var workPackage = await db.WorkPackages.AsNoTracking()
            .SingleOrDefaultAsync(w => w.Id == workPackageId && w.ProjectId == projectId, ct)
            .ConfigureAwait(false);
        if (workPackage is null)
        {
            return new(false, CoreErrorCodes.WorkPackageNotFound);
        }

        if (workPackage.Status is not (WorkPackageStatus.Planned or WorkPackageStatus.Active))
        {
            return new(false, CoreErrorCodes.WorkPackageNotOpen);
        }

        var projectClosed = await db.Projects
            .AnyAsync(p => p.Id == projectId
                && (p.Status == ProjectStatus.Closed || p.Status == ProjectStatus.Cancelled), ct)
            .ConfigureAwait(false);
        if (projectClosed)
        {
            return new(false, CoreErrorCodes.ProjectClosed);
        }

        var code = await db.CostCodes.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == costCodeId, ct)
            .ConfigureAwait(false);
        if (code is null)
        {
            return new(false, CoreErrorCodes.CostCodeNotFound);
        }

        if (!code.IsActive)
        {
            return new(false, CoreErrorCodes.CostCodeInactive);
        }

        if (!code.IsPostable)
        {
            return new(false, CoreErrorCodes.CostCodeNotPostable);
        }

        var linked = await db.WorkPackageCostCodes
            .Where(l => l.WorkPackageId == workPackageId)
            .Select(l => l.CostCodeId)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        if (linked.Count > 0)
        {
            return linked.Contains(costCodeId)
                ? new(true)
                : new(false, CoreErrorCodes.CostCodeNotAllowedForWorkPackage);
        }

        return code.TradeId is null || code.TradeId == workPackage.TradeId
            ? new(true, CoreErrorCodes.WorkPackageNoCostCodes)
            : new(false, CoreErrorCodes.CostCodeNotAllowedForWorkPackage);
    }
}
