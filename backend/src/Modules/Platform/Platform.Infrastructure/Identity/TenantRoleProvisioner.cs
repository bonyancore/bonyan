using System.Data;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// Provisions and reconciles the 16 authoritative system roles and their grants for a tenant (Plan §13).
/// Validates the union of PlatformPermissions.All and all MasterRoleTemplates permission references
/// BEFORE performing any tenant role or grant mutation. Never modifies custom roles, grants, or limits.
/// </summary>
public sealed class TenantRoleProvisioner : ITenantRoleProvisioner
{
    private readonly PlatformDbContext _db;
    private readonly IAuditLog _auditLog;
    private readonly IAuthorizationContext _authContext;
    private readonly ITenantSetter _tenantSetter;
    private readonly IClock _clock;

    public TenantRoleProvisioner(
        PlatformDbContext db,
        IAuditLog auditLog,
        IAuthorizationContext authContext,
        ITenantSetter tenantSetter,
        IClock clock)
    {
        _db = db;
        _auditLog = auditLog;
        _authContext = authContext;
        _tenantSetter = tenantSetter;
        _clock = clock;
    }

    public Task<ReconciliationResult> ProvisionTenantAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
        ReconcileTenantSystemRolesAsync(tenantId, cancellationToken);

    public async Task<ReconciliationResult> ReconcileTenantSystemRolesAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var modulePermissionCodes = ModulePermissionCatalog.All.ToArray();
        var availableModuleCodes = await _db.Permissions
            .AsNoTracking()
            .Where(permission => permission.DeprecatedAt == null && modulePermissionCodes.Contains(permission.Code))
            .Select(permission => permission.Code)
            .ToListAsync(cancellationToken);
        var availableModuleCodeSet = availableModuleCodes.ToHashSet(StringComparer.Ordinal);
        var templates = ModulePermissionCatalog.ApplyDefaultRoleGrants(
            MasterRoleTemplates.All,
            availableModuleCodeSet);

        return await ReconcileCoreAsync(
            tenantId,
            PlatformPermissions.All.Concat(availableModuleCodes).ToHashSet(StringComparer.Ordinal),
            templates,
            cancellationToken);
    }

    /// <summary>
    /// Internal overload supporting deterministic integration tests with custom template/catalogue inputs
    /// (e.g. proving pre-flight failure when a template references a deprecated code absent from PlatformPermissions.All).
    /// </summary>
    public async Task<ReconciliationResult> ReconcileCoreAsync(
        Guid tenantId,
        IReadOnlySet<string> officialCodes,
        IReadOnlyList<SystemRoleTemplate> templates,
        CancellationToken cancellationToken)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var tenantScope = _tenantSetter.BeginScope(tenantIdVo);

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        // Step 1a: Load active (non-deprecated) official permissions from global catalogue
        var officialPermissions = await _db.Permissions
            .AsNoTracking()
            .Where(p => p.DeprecatedAt == null)
            .ToDictionaryAsync(p => p.Code, p => p.Id, StringComparer.Ordinal, cancellationToken);

        // Step 1b: Validate the union of officialCodes AND every permission code referenced by templates
        var requiredActiveCodes = new HashSet<string>(officialCodes, StringComparer.Ordinal);
        foreach (var template in templates)
        {
            foreach (var grant in template.Grants)
            {
                requiredActiveCodes.Add(grant.PermissionCode);
            }
        }

        foreach (var requiredCode in requiredActiveCodes)
        {
            if (!officialPermissions.ContainsKey(requiredCode))
            {
                await transaction.RollbackAsync(cancellationToken);
                throw new MissingPermissionCatalogueException(
                    $"Required active permission '{requiredCode}' is missing or deprecated in platform.permissions. Reconciliation aborted with zero mutations.");
            }
        }

        // Step 1c: Strictly resolve every template grant to its concrete Guid PermissionId upfront
        var resolvedTemplateGrants = new Dictionary<string, IReadOnlyList<(Guid PermissionId, FieldScope FieldScope)>>(StringComparer.Ordinal);
        foreach (var template in templates)
        {
            var resolved = new List<(Guid PermissionId, FieldScope FieldScope)>(template.Grants.Count);
            foreach (var grant in template.Grants)
            {
                if (!officialPermissions.TryGetValue(grant.PermissionCode, out var permissionId))
                {
                    await transaction.RollbackAsync(cancellationToken);
                    throw new MissingPermissionCatalogueException(
                        $"Template '{template.Code}' references unresolved permission '{grant.PermissionCode}'.");
                }
                resolved.Add((permissionId, grant.FieldScope));
            }
            resolvedTemplateGrants[template.Code] = resolved;
        }

        // Step 2: Load existing tenant roles and reconcile system roles only
        var now = _clock.UtcNow;
        var existingRoles = await _db.Roles
            .Where(r => r.TenantId == tenantIdVo)
            .ToListAsync(cancellationToken);

        var existingRolesByCode = existingRoles.ToDictionary(r => r.Code, StringComparer.OrdinalIgnoreCase);

        var rolesAdded = 0;
        var rolesMetadataUpdated = 0;
        var grantsAdded = 0;
        var grantsScopeUpdated = 0;
        var grantsRemoved = 0;

        var addedRoleCodes = new List<string>();
        var updatedRoleCodes = new List<string>();

        foreach (var template in templates)
        {
            if (existingRolesByCode.TryGetValue(template.Code, out var existingRole))
            {
                // Step A: System Role Code Collision Guard — never alter custom roles
                if (!existingRole.IsSystem)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    throw new SystemRoleCodeCollisionException(tenantId, template.Code);
                }

                // Step C: Platform-Owned Metadata Drift Synchronization
                if (existingRole.ReconcileSystemMetadata(
                    template.NameAr,
                    template.NameEn,
                    template.Description,
                    template.Audience,
                    template.IsAssignable,
                    now))
                {
                    rolesMetadataUpdated++;
                    updatedRoleCodes.Add(template.Code);
                }
            }
            else
            {
                // Step B: Missing System Role Repair
                existingRole = Role.CreateSystem(
                    Guid.NewGuid(),
                    tenantIdVo,
                    template.Code,
                    template.NameAr,
                    template.NameEn,
                    template.Description,
                    template.Audience,
                    template.IsAssignable,
                    now);
                _db.Roles.Add(existingRole);
                existingRolesByCode[template.Code] = existingRole;
                rolesAdded++;
                addedRoleCodes.Add(template.Code);
            }
        }

        if (rolesAdded > 0 || rolesMetadataUpdated > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        // Step D: Reconcile grants for every system role (custom roles are never queried or mutated)
        var systemRoleIds = templates.Select(t => existingRolesByCode[t.Code].Id).ToArray();
        var currentGrants = await _db.RolePermissions
            .Where(rp => rp.TenantId == tenantIdVo && systemRoleIds.Contains(rp.RoleId))
            .ToListAsync(cancellationToken);

        var currentGrantsByRole = currentGrants
            .GroupBy(rp => rp.RoleId)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var template in templates)
        {
            var role = existingRolesByCode[template.Code];
            var targetGrants = resolvedTemplateGrants[template.Code];
            var targetByPermId = targetGrants.ToDictionary(g => g.PermissionId, g => g.FieldScope);

            var roleCurrentGrants = currentGrantsByRole.TryGetValue(role.Id, out var list)
                ? list
                : [];
            var currentByPermId = roleCurrentGrants.ToDictionary(g => g.PermissionId);

            // D1 & D2: Add missing grants and update drifted field_scope
            foreach (var (permId, targetScope) in targetGrants)
            {
                if (!currentByPermId.TryGetValue(permId, out var existingGrant))
                {
                    _db.RolePermissions.Add(RolePermission.Create(
                        Guid.NewGuid(),
                        tenantIdVo,
                        role.Id,
                        permId,
                        targetScope,
                        now));
                    grantsAdded++;
                }
                else if (existingGrant.UpdateFieldScope(targetScope))
                {
                    grantsScopeUpdated++;
                }
            }

            // D3: Remove obsolete grants from system role
            foreach (var existingGrant in roleCurrentGrants)
            {
                if (!targetByPermId.ContainsKey(existingGrant.PermissionId))
                {
                    _db.RolePermissions.Remove(existingGrant);
                    grantsRemoved++;
                }
            }
        }

        var authorizationMutations = grantsAdded + grantsScopeUpdated + grantsRemoved;
        var totalMutations = rolesAdded + rolesMetadataUpdated + authorizationMutations;

        if (authorizationMutations > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);

            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE platform.tenants SET permissions_version = permissions_version + 1 WHERE id = {tenantId}",
                cancellationToken);
        }

        if (totalMutations > 0)
        {
            var afterSnapshot = JsonSerializer.Serialize(new
            {
                rolesAdded = addedRoleCodes,
                rolesMetadataUpdated = updatedRoleCodes,
                grantsAdded,
                grantsScopeUpdated,
                grantsRemoved
            });

            var connection = _db.Database.GetDbConnection();
            var dbTransaction = transaction.GetDbTransaction();
            await _auditLog.WriteAsync(
                connection,
                dbTransaction,
                new AuditEntry(
                    TenantId: tenantId,
                    UserId: null,
                    EntityType: "tenant",
                    EntityId: tenantId,
                    Action: "custom",
                    Before: null,
                    After: afterSnapshot,
                    Reason: "Automated platform template reconciliation"),
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        if (authorizationMutations > 0)
        {
            _authContext.InvalidateTenantCache(tenantId);
        }

        return new ReconciliationResult(
            rolesAdded,
            rolesMetadataUpdated,
            grantsAdded,
            grantsScopeUpdated,
            grantsRemoved,
            authorizationMutations > 0);
    }
}
