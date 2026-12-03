using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// Dynamic database-backed authorization context with double-key memory caching (BR-PLT-10, BR-PLT-11):
/// - Version key: tenant_ver:{tenantId} (10s absolute expiration)
/// - Permission snapshot key: perm:{tenantId}:{userId}:{version}:{projectId|tenant} (60s absolute expiration)
/// Evaluates active tenant roles using tenant-local business date (<c>Africa/Cairo</c> default) and,
/// when a project id is supplied, intersects with <c>platform.project_members</c> (BR-PLT-10, BR-PLT-12).
/// Fails closed on any database error without caching transient failures.
/// </summary>
public sealed class AuthorizationContext : IAuthorizationContext
{
    private static readonly TimeSpan VersionCacheTtl = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PermissionCacheTtl = TimeSpan.FromSeconds(60);

    private static readonly EffectiveAuthorizationSnapshot EmptySnapshot = new(
        Array.Empty<string>(),
        new Dictionary<string, FieldScope>(StringComparer.Ordinal));

    private readonly PlatformDbContext _db;
    private readonly IMemoryCache _cache;
    private readonly ITenantSetter _tenantSetter;
    private readonly IClock _clock;
    private readonly ILogger<AuthorizationContext> _logger;

    public AuthorizationContext(
        PlatformDbContext db,
        IMemoryCache cache,
        ITenantSetter tenantSetter,
        IClock clock,
        ILogger<AuthorizationContext> logger)
    {
        _db = db;
        _cache = cache;
        _tenantSetter = tenantSetter;
        _clock = clock;
        _logger = logger;
    }

    public Task<bool> HasPermissionAsync(
        Guid tenantId,
        Guid userId,
        string permissionCode,
        CancellationToken cancellationToken = default) =>
        HasPermissionAsync(tenantId, userId, permissionCode, projectId: null, cancellationToken);

    public async Task<bool> HasPermissionAsync(
        Guid tenantId,
        Guid userId,
        string permissionCode,
        Guid? projectId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty || string.IsNullOrWhiteSpace(permissionCode))
        {
            return false;
        }

        var snapshot = await GetEffectiveAuthorizationAsync(tenantId, userId, projectId, cancellationToken);
        return snapshot.Permissions.ContainsKey(permissionCode);
    }

    public async Task<EffectivePermissionScope> GetPermissionScopeAsync(
        Guid tenantId,
        Guid userId,
        string permissionCode,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty || string.IsNullOrWhiteSpace(permissionCode))
        {
            return EffectivePermissionScope.None;
        }

        var snapshot = await GetEffectiveAuthorizationAsync(tenantId, userId, projectId: null, cancellationToken);
        if (!snapshot.Permissions.TryGetValue(permissionCode, out var scope))
        {
            return EffectivePermissionScope.None;
        }

        return scope == FieldScope.All
            ? EffectivePermissionScope.All
            : EffectivePermissionScope.Own;
    }

    public Task<EffectiveAuthorizationSnapshot> GetEffectiveAuthorizationAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        GetEffectiveAuthorizationAsync(tenantId, userId, projectId: null, cancellationToken);

    public async Task<EffectiveAuthorizationSnapshot> GetEffectiveAuthorizationAsync(
        Guid tenantId,
        Guid userId,
        Guid? projectId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty)
        {
            return EmptySnapshot;
        }

        try
        {
            var tenantMeta = await GetTenantAuthMetadataAsync(tenantId, cancellationToken);
            if (tenantMeta is null)
            {
                return EmptySnapshot;
            }

            var permKey = PermissionCacheKey(tenantId, userId, tenantMeta.PermissionsVersion, projectId);
            if (_cache.TryGetValue<EffectiveAuthorizationSnapshot>(permKey, out var cached) && cached is not null)
            {
                return cached;
            }

            var loaded = await LoadEffectiveAuthorizationFromDbAsync(
                tenantId,
                userId,
                projectId,
                tenantMeta.TimeZone,
                cancellationToken);

            _cache.Set(permKey, loaded, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = PermissionCacheTtl
            });

            return loaded;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Fail closed on database or infrastructure outage; never cache failure state
            _logger.LogWarning(
                ex,
                "Dynamic authorization lookup failed for TenantId={TenantId}, UserId={UserId}, ProjectId={ProjectId}. Failing closed.",
                tenantId,
                userId,
                projectId);
            return EmptySnapshot;
        }
    }

    public void InvalidateTenantCache(Guid tenantId)
    {
        if (tenantId != Guid.Empty)
        {
            _cache.Remove(VersionCacheKey(tenantId));
        }
    }

    private async Task<TenantAuthMetadata?> GetTenantAuthMetadataAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var verKey = VersionCacheKey(tenantId);
        if (_cache.TryGetValue<TenantAuthMetadata>(verKey, out var cachedMeta) && cachedMeta is not null)
        {
            return cachedMeta;
        }

        var row = await _db.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new TenantAuthMetadata(t.PermissionsVersion, t.TimeZone))
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        _cache.Set(verKey, row, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = VersionCacheTtl
        });

        return row;
    }

    private async Task<EffectiveAuthorizationSnapshot> LoadEffectiveAuthorizationFromDbAsync(
        Guid tenantId,
        Guid userId,
        Guid? projectId,
        string? tenantTimeZone,
        CancellationToken cancellationToken)
    {
        var tenantIdVo = TenantId.From(tenantId);
        var today = TenantTimeZoneHelper.GetTenantToday(_clock, tenantTimeZone);

        using var tenantScope = _tenantSetter.BeginScope(tenantIdVo);

        // Ensure user is active in this tenant (explicit TenantId predicate + PostgreSQL RLS)
        var isActiveUser = await _db.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(u => u.TenantId == tenantIdVo && u.Id == userId && u.Status == UserStatus.Active, cancellationToken);

        if (!isActiveUser)
        {
            return EmptySnapshot;
        }

        // Load active roles for the user today (in tenant local timezone)
        var activeRoles = await (
            from ur in _db.UserRoles.IgnoreQueryFilters().AsNoTracking()
            join r in _db.Roles.IgnoreQueryFilters().AsNoTracking() on new { ur.TenantId, ur.RoleId } equals new { r.TenantId, RoleId = r.Id }
            where ur.TenantId == tenantIdVo
               && r.TenantId == tenantIdVo
               && ur.UserId == userId
               && (ur.ValidFrom == null || ur.ValidFrom <= today)
               && (ur.ValidTo == null || ur.ValidTo >= today)
            select new { r.Id, r.Code }
        ).ToListAsync(cancellationToken);

        if (activeRoles.Count == 0)
        {
            return EmptySnapshot;
        }

        var isProjectMember = true;
        if (projectId.HasValue)
        {
            var membership = await _db.ProjectMembers
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(pm => pm.TenantId == tenantIdVo
                          && pm.ProjectId == projectId.Value
                          && pm.UserId == userId
                          && (pm.EndedOn == null || pm.EndedOn >= today))
                .Select(pm => new { pm.RoleCodes })
                .FirstOrDefaultAsync(cancellationToken);

            if (membership is null)
            {
                isProjectMember = false;
            }
            else if (membership.RoleCodes.Length > 0)
            {
                // BR-PLT-10: restrict active tenant roles to project_members.role_codes when non-empty
                var allowedRoleCodes = new HashSet<string>(membership.RoleCodes, StringComparer.OrdinalIgnoreCase);
                activeRoles = activeRoles
                    .Where(r => allowedRoleCodes.Contains(r.Code))
                    .ToList();

                if (activeRoles.Count == 0)
                {
                    return EmptySnapshot;
                }
            }
        }

        var roleIds = activeRoles.Select(r => r.Id).Distinct().ToArray();
        var roleCodes = activeRoles.Select(r => r.Code).Distinct(StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToArray();

        // Load effective permission grants across active roles
        var grants = await (
            from rp in _db.RolePermissions.IgnoreQueryFilters().AsNoTracking()
            join p in _db.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
            where rp.TenantId == tenantIdVo && roleIds.Contains(rp.RoleId)
            select new { p.Code, rp.FieldScope, p.IsProjectScoped }
        ).ToListAsync(cancellationToken);

        var permissionScopes = new Dictionary<string, FieldScope>(StringComparer.Ordinal);
        foreach (var grant in grants)
        {
            // BR-PLT-10 / BR-PLT-12: when evaluated for a project the user is not an active member of,
            // exclude project-scoped permissions (non-project-scoped permissions like platform.project.view_all remain).
            if (projectId.HasValue && !isProjectMember && grant.IsProjectScoped)
            {
                continue;
            }

            if (permissionScopes.TryGetValue(grant.Code, out var existing))
            {
                // All wins over Own (Plan §11.2)
                if (existing == FieldScope.Own && grant.FieldScope == FieldScope.All)
                {
                    permissionScopes[grant.Code] = FieldScope.All;
                }
            }
            else
            {
                permissionScopes[grant.Code] = grant.FieldScope;
            }
        }

        return new EffectiveAuthorizationSnapshot(roleCodes, permissionScopes);
    }

    private sealed record TenantAuthMetadata(long PermissionsVersion, string? TimeZone);

    private static string VersionCacheKey(Guid tenantId) => $"tenant_ver:{tenantId:N}";
    private static string PermissionCacheKey(Guid tenantId, Guid userId, long version, Guid? projectId) =>
        projectId.HasValue
            ? $"perm:{tenantId:N}:{userId:N}:{version}:{projectId.Value:N}"
            : $"perm:{tenantId:N}:{userId:N}:{version}:tenant";
}
