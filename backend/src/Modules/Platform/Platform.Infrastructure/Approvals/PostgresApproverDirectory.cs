using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Platform.Infrastructure.Approvals;

/// <summary>
/// Production PostgreSQL implementation of IApproverDirectory (PLT-107, Plan §20).
/// Single responsibility: resolves active users holding matching role codes for the tenant.
/// Financial limit comparisons and currency conversions remain owned by PLT-208.
/// </summary>
public sealed class PostgresApproverDirectory : IApproverDirectory
{
    private readonly PlatformDbContext _db;
    private readonly ITenantSetter _tenantSetter;
    private readonly IClock _clock;

    public PostgresApproverDirectory(
        PlatformDbContext db,
        ITenantSetter tenantSetter,
        IClock clock)
    {
        _db = db;
        _tenantSetter = tenantSetter;
        _clock = clock;
    }

    public async Task<IReadOnlyList<ApproverCandidate>> ResolveAsync(
        ApprovalResolutionRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.TenantId == Guid.Empty || request.Roles.Count == 0)
        {
            return Array.Empty<ApproverCandidate>();
        }

        var tenantIdVo = TenantId.From(request.TenantId);
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var roleCodes = request.Roles
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.Trim().ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (roleCodes.Length == 0)
        {
            return Array.Empty<ApproverCandidate>();
        }

        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        var rows = await (
            from ur in _db.UserRoles.AsNoTracking()
            join r in _db.Roles.AsNoTracking() on new { ur.TenantId, ur.RoleId } equals new { r.TenantId, RoleId = r.Id }
            join u in _db.Users.AsNoTracking() on new { ur.TenantId, ur.UserId } equals new { u.TenantId, UserId = u.Id }
            where ur.TenantId == tenantIdVo
               && roleCodes.Contains(r.Code)
               && u.Status == UserStatus.Active
               && (ur.ValidFrom == null || ur.ValidFrom <= today)
               && (ur.ValidTo == null || ur.ValidTo >= today)
            select new { u.Id, r.Code }
        ).Distinct().ToListAsync(cancellationToken);

        return rows
            .Select(x => new ApproverCandidate(x.Id, x.Code, IsActive: true))
            .ToList();
    }
}
