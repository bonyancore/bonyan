using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Platform.Infrastructure.Identity;

internal sealed class ProjectVisibilityService(
    PlatformDbContext db,
    IAuthorizationContext authorization) : IProjectVisibilityService
{
    private const string ViewAllPermission = "platform.project.view_all";

    public async Task<ProjectVisibilityScope> GetVisibilityAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty)
        {
            return new ProjectVisibilityScope(false, new HashSet<Guid>());
        }

        var hasViewAll = await authorization
            .HasPermissionAsync(tenantId, userId, ViewAllPermission, cancellationToken)
            .ConfigureAwait(false);

        if (hasViewAll)
        {
            return new ProjectVisibilityScope(true, new HashSet<Guid>());
        }

        var tenantIdVo = new TenantId(tenantId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var projectIds = await db.ProjectMembers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(m => m.TenantId == tenantIdVo
                && m.UserId == userId
                && (m.EndedOn == null || m.EndedOn >= today))
            .Select(m => m.ProjectId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new ProjectVisibilityScope(false, new HashSet<Guid>(projectIds));
    }

    public async Task<bool> CanAccessProjectAsync(
        Guid tenantId,
        Guid userId,
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty || projectId == Guid.Empty)
        {
            return false;
        }

        var visibility = await GetVisibilityAsync(tenantId, userId, cancellationToken).ConfigureAwait(false);
        return visibility.CanAccess(projectId);
    }
}
