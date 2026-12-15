using Construction.Core.Contracts.Queries;
using Construction.Kernel.Tenancy;
using Construction.Platform.Core.Application.Identity;

namespace Construction.Core.Infrastructure.Adapters;

/// <summary>Spec 02 §7.2: Core answers <c>GET /projects/{id}/members</c> from the Platform membership table.</summary>
internal sealed class ProjectMembersDirectory(IProjectMembershipService members, ITenantContext tenant)
    : IProjectMembersDirectory
{
    public async Task<IReadOnlyList<ProjectMemberDto>> ListAsync(
        Guid projectId, bool includeEnded = false, CancellationToken cancellationToken = default)
    {
        if (!tenant.HasTenant)
        {
            return [];
        }

        var rows = await members
            .ListMembersAsync(tenant.Current.Value, projectId, includeEnded, cancellationToken)
            .ConfigureAwait(false);

        return
        [
            .. rows.Select(row => new ProjectMemberDto(
                row.UserId, row.Email, row.FullNameAr, row.FullNameEn,
                row.RoleCodes, row.CanSeeCosts, row.EndedOn, row.IsActive))
        ];
    }
}
