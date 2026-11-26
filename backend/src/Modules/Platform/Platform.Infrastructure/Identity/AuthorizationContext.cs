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
/// Dynamic database-backed authorization context with double-key memory caching (BR-PLT-11):
/// - Version key: tenant_ver:{tenantId} (10s absolute expiration)
/// - Permission snapshot key: perm:{tenantId}:{userId}:{version} (60s absolute expiration)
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

    public async Task<bool> HasPermissionAsync(
        Guid tenantId,
        Guid userId,
        string permissionCode,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty || string.IsNullOrWhiteSpace(permissionCode))
        {
            return false;
        }

        var snapshot = await GetEffectiveAuthorizationAsync(tenantId, userId, cancellationToken);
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

        var snapshot = await GetEffectiveAuthorizationAsync(tenantId, userId, cancellationToken);
        if (!snapshot.Permissions.TryGetValue(permissionCode, out var scope))
        {
            return EffectivePermissionScope.None;
        }

        return scope == FieldScope.All
            ? EffectivePermissionScope.All
            : EffectivePermissionScope.Own;
    }

    public async Task<EffectiveAuthorizationSnapshot> GetEffectiveAuthorizationAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty)
        {
            return EmptySnapshot;
        }

        try
        {
            var version = await GetTenantPermissionsVersionAsync(tenantId, cancellationToken);
            if (!version.HasValue)
            {
                return EmptySnapshot;
            }

            var permKey = PermissionCacheKey(tenantId, userId, version.Value);
            if (_cache.TryGetValue<EffectiveAuthorizationSnapshot>(permKey, out var cached) && cached is not null)
            {
                return cached;
            }

            var loaded = await LoadEffectiveAuthorizationFromDbAsync(tenantId, userId, cancellationToken);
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
                "Dynamic authorization lookup failed for TenantId={TenantId}, UserId={UserId}. Failing closed.",
                tenantId,
                userId);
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

    private async Task<long?> GetTenantPermissionsVersionAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var verKey = VersionCacheKey(tenantId);
        if (_cache.TryGetValue<long>(verKey, out var cachedVersion))
        {
            return cachedVersion;
        }

        var dbVersion = await _db.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => (long?)t.PermissionsVersion)
            .SingleOrDefaultAsync(cancellationToken);

        if (!dbVersion.HasValue)
        {
            return null;
        }

        _cache.Set(verKey, dbVersion.Value, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = VersionCacheTtl
        });

        return dbVersion.Value;
    }

    private async Task<EffectiveAuthorizationSnapshot> LoadEffectiveAuthorizationFromDbAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var tenantIdVo = TenantId.From(tenantId);
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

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

        // Load active roles for the user today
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

        var roleIds = activeRoles.Select(r => r.Id).Distinct().ToArray();
        var roleCodes = activeRoles.Select(r => r.Code).Distinct(StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToArray();

        // Load effective permission grants across active roles (non-revoking interim behavior on deprecated_at per Plan §14.2)
        var grants = await (
            from rp in _db.RolePermissions.IgnoreQueryFilters().AsNoTracking()
            join p in _db.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
            where rp.TenantId == tenantIdVo && roleIds.Contains(rp.RoleId)
            select new { p.Code, rp.FieldScope }
        ).ToListAsync(cancellationToken);

        var permissionScopes = new Dictionary<string, FieldScope>(StringComparer.Ordinal);
        foreach (var grant in grants)
        {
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

    private static string VersionCacheKey(Guid tenantId) => $"tenant_ver:{tenantId:N}";
    private static string PermissionCacheKey(Guid tenantId, Guid userId, long version) => $"perm:{tenantId:N}:{userId:N}:{version}";
}
