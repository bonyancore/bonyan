using System.Security.Claims;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// Request-scoped <see cref="IProjectContext"/> implementation (Spec 01 §6.2 BR-PLT-12, BR-PLT-13).
/// Computes the user's visible project set once per request and reuses it across all checks.
/// </summary>
public sealed class ProjectContext : IProjectContext
{
    public const string ProjectViewAllPermission = "platform.project.view_all";

    private readonly PlatformDbContext _db;
    private readonly IAuthorizationContext _authorizationContext;
    private readonly ITenantContext _tenantContext;
    private readonly ITenantSetter _tenantSetter;
    private readonly IUserContext _userContext;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClock _clock;

    private VisibleProjectsResult? _cachedVisibleProjects;

    public ProjectContext(
        PlatformDbContext db,
        IAuthorizationContext authorizationContext,
        ITenantContext tenantContext,
        ITenantSetter tenantSetter,
        IUserContext userContext,
        IHttpContextAccessor httpContextAccessor,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(authorizationContext);
        ArgumentNullException.ThrowIfNull(tenantContext);
        ArgumentNullException.ThrowIfNull(tenantSetter);
        ArgumentNullException.ThrowIfNull(userContext);
        ArgumentNullException.ThrowIfNull(httpContextAccessor);
        ArgumentNullException.ThrowIfNull(clock);

        _db = db;
        _authorizationContext = authorizationContext;
        _tenantContext = tenantContext;
        _tenantSetter = tenantSetter;
        _userContext = userContext;
        _httpContextAccessor = httpContextAccessor;
        _clock = clock;
    }

    public async Task<Result> EnsureAccessAsync(
        Guid projectId,
        bool isWrite,
        string? requiredPermissionCode = null,
        CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty)
        {
            return Result.Failure(NotFoundError());
        }

        var visible = await GetVisibleProjectsAsync(cancellationToken).ConfigureAwait(false);

        // Active project member can read and write, subject to BR-PLT-10 project-level role_codes narrowing.
        if (visible.ProjectIds.Contains(projectId))
        {
            if (!string.IsNullOrWhiteSpace(requiredPermissionCode))
            {
                if (!TryResolveTenantAndUser(out var tenantId, out var userId))
                {
                    return Result.Failure(ForbiddenError());
                }

                var allowedOnProject = await _authorizationContext
                    .HasPermissionAsync(tenantId, userId, requiredPermissionCode, projectId, cancellationToken)
                    .ConfigureAwait(false);

                if (!allowedOnProject)
                {
                    return Result.Failure(ForbiddenError());
                }
            }

            return Result.Success();
        }

        // BR-PLT-12: platform.project.view_all bypasses membership for READS ONLY, never writes.
        if (!isWrite && visible.HasViewAll)
        {
            if (!string.IsNullOrWhiteSpace(requiredPermissionCode))
            {
                if (!TryResolveTenantAndUser(out var tenantId, out var userId))
                {
                    return Result.Failure(ForbiddenError());
                }

                var allowedTenantRead = await _authorizationContext
                    .HasPermissionAsync(tenantId, userId, requiredPermissionCode, cancellationToken)
                    .ConfigureAwait(false);

                if (!allowedTenantRead)
                {
                    return Result.Failure(ForbiddenError());
                }
            }

            return Result.Success();
        }

        return Result.Failure(NotFoundError());
    }

    public async Task<VisibleProjectsResult> GetVisibleProjectsAsync(
        CancellationToken cancellationToken = default)
    {
        if (_cachedVisibleProjects is not null)
        {
            return _cachedVisibleProjects;
        }

        if (!TryResolveTenantAndUser(out var tenantId, out var userId))
        {
            _cachedVisibleProjects = new VisibleProjectsResult(false, new HashSet<Guid>());
            return _cachedVisibleProjects;
        }

        var hasViewAll = await _authorizationContext
            .HasPermissionAsync(tenantId, userId, ProjectViewAllPermission, cancellationToken)
            .ConfigureAwait(false);

        var tenantTimeZone = await _db.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.TimeZone)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        var today = TenantTimeZoneHelper.GetTenantToday(_clock, tenantTimeZone);
        var tenantIdVo = TenantId.From(tenantId);

        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        var projectIds = await _db.ProjectMembers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(pm => pm.TenantId == tenantIdVo
                      && pm.UserId == userId
                      && (pm.EndedOn == null || pm.EndedOn >= today))
            .Select(pm => pm.ProjectId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        _cachedVisibleProjects = new VisibleProjectsResult(hasViewAll, new HashSet<Guid>(projectIds));
        return _cachedVisibleProjects;
    }

    public async Task<ProjectMemberEffectiveScope?> GetMemberScopeAsync(
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty || !TryResolveTenantAndUser(out var tenantId, out var userId))
        {
            return null;
        }

        var tenantTimeZone = await _db.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.TimeZone)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        var today = TenantTimeZoneHelper.GetTenantToday(_clock, tenantTimeZone);
        var tenantIdVo = TenantId.From(tenantId);

        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        var member = await _db.ProjectMembers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                pm => pm.TenantId == tenantIdVo
                   && pm.ProjectId == projectId
                   && pm.UserId == userId
                   && (pm.EndedOn == null || pm.EndedOn >= today),
                cancellationToken)
            .ConfigureAwait(false);

        if (member is null)
        {
            return null;
        }

        var limits = member.ParseLimits()
            .ToDictionary(
                kv => kv.Key,
                kv => new ProjectMemberLimitDto(kv.Value.MaxAmount, kv.Value.Currency),
                StringComparer.Ordinal);

        return new ProjectMemberEffectiveScope(
            member.ProjectId,
            member.RoleCodes,
            limits,
            member.CanSeeCosts,
            member.EndedOn);
    }

    private bool TryResolveTenantAndUser(out Guid tenantId, out Guid userId)
    {
        tenantId = _tenantContext.HasTenant ? _tenantContext.Current.Value : Guid.Empty;
        userId = _userContext.UserId ?? Guid.Empty;

        var principal = _httpContextAccessor.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated == true)
        {
            if (tenantId == Guid.Empty
                && Guid.TryParse(principal.FindFirstValue("tid"), out var claimTenantId))
            {
                tenantId = claimTenantId;
            }

            if (userId == Guid.Empty)
            {
                var rawUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? principal.FindFirstValue("sub");
                if (Guid.TryParse(rawUserId, out var claimUserId))
                {
                    userId = claimUserId;
                }
            }
        }

        return tenantId != Guid.Empty && userId != Guid.Empty;
    }

    private static Error NotFoundError() =>
        Error.NotFound(
            PlatformErrorCodes.NotFound,
            PlatformErrorCodes.English(PlatformErrorCodes.NotFound));

    private static Error ForbiddenError() =>
        Error.Forbidden(
            PlatformErrorCodes.Forbidden,
            PlatformErrorCodes.English(PlatformErrorCodes.Forbidden));
}
