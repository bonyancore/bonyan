using System.Data;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// Application service for RBAC role, permission, limit, and user-role management (Spec 01 §7.3).
/// Enforces BR-PLT-04 (row-locked last tenant admin), BR-PLT-11 (permissions_version), BR-PLT-14 (immutability &amp; cloning),
/// BR-PLT-16 (sensitive reason, canonical audit, and transactional outbox security notifications),
/// BR-PLT-19 (base currency limits), and transactional IAuditLog writes.
/// </summary>
public sealed class RoleService : IRoleService
{
    private const string RoleManagePermission = "platform.role.manage";
    private const string AuditActionCreate = "create";
    private const string AuditActionUpdate = "update";
    private const string AuditActionDelete = "delete";
    private const string AuditActionPermissionChange = "permission_change";
    private const string AuditActionRoleChange = "role_change";

    private readonly PlatformDbContext _db;
    private readonly IAuditLog _auditLog;
    private readonly IAuthorizationContext _authContext;
    private readonly ITenantSetter _tenantSetter;
    private readonly IClock _clock;
    private readonly IOutbox _outbox;

    public RoleService(
        PlatformDbContext db,
        IAuditLog auditLog,
        IAuthorizationContext authContext,
        ITenantSetter tenantSetter,
        IClock clock,
        IOutbox outbox)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(authContext);
        ArgumentNullException.ThrowIfNull(tenantSetter);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(outbox);

        _db = db;
        _auditLog = auditLog;
        _authContext = authContext;
        _tenantSetter = tenantSetter;
        _clock = clock;
        _outbox = outbox;
    }

    public async Task<IReadOnlyList<PermissionCatalogueItemDto>> GetPermissionsCatalogueAsync(
        string? moduleFilter,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Permissions
            .AsNoTracking()
            .Where(p => p.DeprecatedAt == null);

        if (!string.IsNullOrWhiteSpace(moduleFilter))
        {
            var normalized = moduleFilter.Trim().ToLowerInvariant();
            query = query.Where(p => p.Module == normalized);
        }

        return await query
            .OrderBy(p => p.Code)
            .Select(p => new PermissionCatalogueItemDto(
                p.Id,
                p.Code,
                p.Module,
                p.Resource,
                p.Action,
                p.NameAr,
                p.NameEn,
                p.Description,
                p.IsAmountLimited,
                p.IsProjectScoped,
                p.IsSensitive,
                p.MinPlan,
                p.Release))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RoleSummaryDto>> ListRolesAsync(
        Guid tenantId,
        string? kindFilter,
        string? audienceFilter,
        bool? isAssignableFilter,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        var query = _db.Roles
            .AsNoTracking()
            .Where(r => r.TenantId == tenantIdVo);

        if (!string.IsNullOrWhiteSpace(kindFilter))
        {
            var k = kindFilter.Trim().ToLowerInvariant();
            query = query.Where(r => r.Kind == k);
        }

        if (!string.IsNullOrWhiteSpace(audienceFilter))
        {
            var a = audienceFilter.Trim().ToLowerInvariant();
            query = query.Where(r => r.Audience == a);
        }

        if (isAssignableFilter.HasValue)
        {
            query = query.Where(r => r.IsAssignable == isAssignableFilter.Value);
        }

        return await query
            .OrderBy(r => r.Kind)
            .ThenBy(r => r.Code)
            .Select(r => new RoleSummaryDto(
                r.Id,
                r.Code,
                r.NameAr,
                r.NameEn,
                r.Description,
                r.Kind,
                r.Audience,
                r.IsAssignable,
                r.CreatedAt,
                r.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<Result<RoleDetailDto>> GetRoleByIdAsync(
        Guid tenantId,
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        var role = await _db.Roles
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.TenantId == tenantIdVo && r.Id == roleId, cancellationToken);

        if (role is null)
        {
            return Result.Failure<RoleDetailDto>(Error.NotFound(
                PlatformErrorCodes.RoleNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.RoleNotFound)));
        }

        var permissions = await LoadRolePermissionsAsync(tenantIdVo, roleId, cancellationToken);
        var limits = await LoadRoleLimitsAsync(tenantIdVo, roleId, cancellationToken);

        return Result.Success(MapRoleDetail(role, permissions, limits));
    }

    public async Task<Result<RoleDetailDto>> CreateRoleAsync(
        Guid tenantId,
        Guid actorId,
        CreateRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        Role newRole;
        try
        {
            newRole = Role.CreateCustom(
                Guid.NewGuid(),
                tenantIdVo,
                request.Code,
                request.NameAr,
                request.NameEn,
                request.Description,
                _clock.UtcNow);
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<RoleDetailDto>(Error.Validation(ex.Code, ex.Message));
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var codeExists = await _db.Roles
            .AnyAsync(r => r.TenantId == tenantIdVo && r.Code == newRole.Code, cancellationToken);
        if (codeExists)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure<RoleDetailDto>(Error.Conflict(
                PlatformErrorCodes.RoleCodeTaken,
                PlatformErrorCodes.English(PlatformErrorCodes.RoleCodeTaken)));
        }

        string? clonedFromCode = null;
        var trimmedReason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        var clonedGrantRows = new List<(Guid PermissionId, string Code, FieldScope FieldScope, bool IsSensitive)>();
        var clonedLimitRows = new List<(string RecordType, decimal MaxAmount, bool IsUnlimited, string Currency)>();

        if (!string.IsNullOrWhiteSpace(request.CloneFrom))
        {
            var sourceCode = request.CloneFrom.Trim().ToLowerInvariant();
            var sourceRole = await _db.Roles
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.TenantId == tenantIdVo && r.Code == sourceCode, cancellationToken);

            if (sourceRole is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<RoleDetailDto>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    $"Source role '{request.CloneFrom}' was not found."));
            }

            if (sourceRole.IsExternal)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<RoleDetailDto>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    "External roles cannot be cloned into custom internal roles in Wave 1."));
            }

            var tenantConfig = await _db.Tenants
                .AsNoTracking()
                .Where(t => t.Id == tenantId)
                .Select(t => new { t.PlanCode, t.BaseCurrency })
                .SingleOrDefaultAsync(cancellationToken);

            var tenantPlan = tenantConfig?.PlanCode ?? "starter";
            var baseCurrency = tenantConfig?.BaseCurrency ?? "EGP";

            var sourceGrants = await (
                from rp in _db.RolePermissions.AsNoTracking()
                join p in _db.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
                where rp.TenantId == tenantIdVo && rp.RoleId == sourceRole.Id
                orderby p.Code
                select new { rp.PermissionId, rp.FieldScope, Permission = p }
            ).ToListAsync(cancellationToken);

            // BR-PLT-14: custom role cannot hold platform.role.manage unless cloned directly from system tenant_admin,
            // and cannot hold any permission whose min_plan exceeds the tenant plan.
            var allowRoleManage = sourceRole.IsSystem
                && string.Equals(sourceRole.Code, Role.TenantAdminCode, StringComparison.OrdinalIgnoreCase);

            var sensitiveTouched = false;
            foreach (var grant in sourceGrants)
            {
                if (grant.Permission.IsDeprecated)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<RoleDetailDto>(Error.Validation(
                        PlatformErrorCodes.ValidationFailed,
                        $"Deprecated permission '{grant.Permission.Code}' cannot be newly granted."));
                }

                if (!IsPlanSufficient(tenantPlan, grant.Permission.MinPlan))
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<RoleDetailDto>(Error.Validation(
                        PlatformErrorCodes.PermissionPlanBlocked,
                        $"Permission '{grant.Permission.Code}' requires plan '{grant.Permission.MinPlan}' (tenant plan is '{tenantPlan}')."));
                }

                if (!allowRoleManage && string.Equals(grant.Permission.Code, RoleManagePermission, StringComparison.Ordinal))
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<RoleDetailDto>(Error.Validation(
                        PlatformErrorCodes.ValidationFailed,
                        "Custom roles cannot be granted 'platform.role.manage' unless cloned from 'tenant_admin'."));
                }

                if (grant.Permission.IsSensitive)
                {
                    sensitiveTouched = true;
                }

                clonedGrantRows.Add((grant.PermissionId, grant.Permission.Code, grant.FieldScope, grant.Permission.IsSensitive));
            }

            // BR-PLT-16: Sensitive permissions can be granted only with a reason
            if (sensitiveTouched && trimmedReason is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<RoleDetailDto>(Error.Validation(
                    PlatformErrorCodes.SensitiveReasonRequired,
                    PlatformErrorCodes.English(PlatformErrorCodes.SensitiveReasonRequired)));
            }

            var sourceLimits = await _db.RoleLimits
                .AsNoTracking()
                .Where(rl => rl.TenantId == tenantIdVo && rl.RoleId == sourceRole.Id)
                .OrderBy(rl => rl.RecordType)
                .ToListAsync(cancellationToken);

            foreach (var limit in sourceLimits)
            {
                var currency = (limit.Currency ?? string.Empty).Trim().ToUpperInvariant();
                if (!string.Equals(currency, baseCurrency, StringComparison.OrdinalIgnoreCase))
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<RoleDetailDto>(Error.Validation(
                        PlatformErrorCodes.ValidationFailed,
                        $"Limit currency '{currency}' must match tenant base currency '{baseCurrency}' (BR-PLT-19)."));
                }

                clonedLimitRows.Add((limit.RecordType, limit.MaxAmount, limit.IsUnlimited, currency));
            }

            clonedFromCode = sourceRole.Code;
        }

        _db.Roles.Add(newRole);

        var now = _clock.UtcNow;
        foreach (var grant in clonedGrantRows)
        {
            _db.RolePermissions.Add(RolePermission.Create(
                Guid.NewGuid(),
                tenantIdVo,
                newRole.Id,
                grant.PermissionId,
                grant.FieldScope,
                now));
        }

        foreach (var limit in clonedLimitRows)
        {
            _db.RoleLimits.Add(RoleLimit.Create(
                Guid.NewGuid(),
                tenantIdVo,
                newRole.Id,
                limit.RecordType,
                limit.MaxAmount,
                limit.IsUnlimited,
                limit.Currency));
        }

        var sensitiveClonedCodes = clonedGrantRows
            .Where(g => g.IsSensitive)
            .Select(g => g.Code)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();

        Guid? correlationId = null;
        if (sensitiveClonedCodes.Length > 0)
        {
            correlationId = await StageSensitiveGrantOutboxEventAsync(
                tenantId,
                tenantIdVo,
                actorId,
                newRole,
                sensitiveClonedCodes,
                now,
                cancellationToken);
        }

        // Write immutable canonical create audit event on the same transaction (D1 & D2: includes cloned permissions & limits).
        // 0 members assigned => no permissions_version bump.
        var afterSnapshot = JsonSerializer.Serialize(new
        {
            code = newRole.Code,
            nameAr = newRole.NameAr,
            nameEn = newRole.NameEn,
            description = newRole.Description,
            kind = newRole.Kind,
            audience = newRole.Audience,
            isAssignable = newRole.IsAssignable,
            clonedFrom = clonedFromCode,
            permissions = clonedGrantRows
                .OrderBy(g => g.Code, StringComparer.Ordinal)
                .Select(g => new { permission_code = g.Code, field_scope = g.FieldScope.ToDbValue() })
                .ToArray(),
            limits = clonedLimitRows
                .OrderBy(l => l.RecordType, StringComparer.Ordinal)
                .Select(l => new { record_type = l.RecordType, max_amount = l.MaxAmount, is_unlimited = l.IsUnlimited, currency = l.Currency })
                .ToArray()
        });

        await _auditLog.WriteAsync(
            _db.Database.GetDbConnection(),
            transaction.GetDbTransaction(),
            new AuditEntry(
                TenantId: tenantId,
                UserId: actorId,
                EntityType: "role",
                EntityId: newRole.Id,
                Action: AuditActionCreate,
                Before: null,
                After: afterSnapshot,
                Reason: trimmedReason,
                CorrelationId: correlationId),
            cancellationToken);

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var permissions = await LoadRolePermissionsAsync(tenantIdVo, newRole.Id, cancellationToken);
        var limits = await LoadRoleLimitsAsync(tenantIdVo, newRole.Id, cancellationToken);
        return Result.Success(MapRoleDetail(newRole, permissions, limits));
    }

    public async Task<Result<RoleDetailDto>> UpdateRoleAsync(
        Guid tenantId,
        Guid actorId,
        Guid roleId,
        UpdateRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var role = await _db.Roles
            .FirstOrDefaultAsync(r => r.TenantId == tenantIdVo && r.Id == roleId, cancellationToken);

        if (role is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure<RoleDetailDto>(Error.NotFound(
                PlatformErrorCodes.RoleNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.RoleNotFound)));
        }

        var beforeSnapshot = JsonSerializer.Serialize(new
        {
            nameAr = role.NameAr,
            nameEn = role.NameEn,
            description = role.Description
        });

        bool changed;
        try
        {
            changed = role.UpdateMetadata(request.NameAr, request.NameEn, request.Description, _clock.UtcNow);
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure<RoleDetailDto>(Error.Validation(ex.Code, ex.Message));
        }

        if (changed)
        {
            await _db.SaveChangesAsync(cancellationToken);

            var afterSnapshot = JsonSerializer.Serialize(new
            {
                nameAr = role.NameAr,
                nameEn = role.NameEn,
                description = role.Description
            });

            // Display metadata update does NOT increment permissions_version (Plan §12.1)
            await _auditLog.WriteAsync(
                _db.Database.GetDbConnection(),
                transaction.GetDbTransaction(),
                new AuditEntry(
                    TenantId: tenantId,
                    UserId: actorId,
                    EntityType: "role",
                    EntityId: role.Id,
                    Action: AuditActionUpdate,
                    Before: beforeSnapshot,
                    After: afterSnapshot),
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        var permissions = await LoadRolePermissionsAsync(tenantIdVo, roleId, cancellationToken);
        var limits = await LoadRoleLimitsAsync(tenantIdVo, roleId, cancellationToken);
        return Result.Success(MapRoleDetail(role, permissions, limits));
    }

    public async Task<Result> DeleteRoleAsync(
        Guid tenantId,
        Guid actorId,
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var role = await _db.Roles
            .FirstOrDefaultAsync(r => r.TenantId == tenantIdVo && r.Id == roleId, cancellationToken);

        if (role is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure(Error.NotFound(
                PlatformErrorCodes.RoleNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.RoleNotFound)));
        }

        try
        {
            role.EnsureDeletable();
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure(Error.Validation(ex.Code, ex.Message));
        }

        // Fail-Safe Assignment Integrity: block deletion if ANY user_roles row references this role
        // (active, scheduled valid_from > today, OR expired valid_to < today)
        var hasAnyAssignments = await _db.UserRoles
            .AnyAsync(ur => ur.TenantId == tenantIdVo && ur.RoleId == roleId, cancellationToken);

        if (hasAnyAssignments)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure(Error.Conflict(
                PlatformErrorCodes.RoleInUse,
                PlatformErrorCodes.English(PlatformErrorCodes.RoleInUse)));
        }

        var beforeSnapshot = JsonSerializer.Serialize(new
        {
            code = role.Code,
            nameAr = role.NameAr,
            nameEn = role.NameEn,
            description = role.Description,
            kind = role.Kind,
            audience = role.Audience
        });

        _db.Roles.Remove(role);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && pg.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure(Error.Conflict(
                PlatformErrorCodes.RoleInUse,
                PlatformErrorCodes.English(PlatformErrorCodes.RoleInUse)));
        }

        // 0 assignments exist => no permissions_version bump required
        await _auditLog.WriteAsync(
            _db.Database.GetDbConnection(),
            transaction.GetDbTransaction(),
            new AuditEntry(
                TenantId: tenantId,
                UserId: actorId,
                EntityType: "role",
                EntityId: role.Id,
                Action: AuditActionDelete,
                Before: beforeSnapshot,
                After: null),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<RolePermissionDto>>> GetRolePermissionsAsync(
        Guid tenantId,
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        var exists = await _db.Roles
            .AsNoTracking()
            .AnyAsync(r => r.TenantId == tenantIdVo && r.Id == roleId, cancellationToken);

        if (!exists)
        {
            return Result.Failure<IReadOnlyList<RolePermissionDto>>(Error.NotFound(
                PlatformErrorCodes.RoleNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.RoleNotFound)));
        }

        var permissions = await LoadRolePermissionsAsync(tenantIdVo, roleId, cancellationToken);
        return Result.Success(permissions);
    }

    public async Task<Result<IReadOnlyList<RolePermissionDto>>> SetRolePermissionsAsync(
        Guid tenantId,
        Guid actorId,
        Guid roleId,
        SetRolePermissionsRequest request,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var role = await _db.Roles
            .FirstOrDefaultAsync(r => r.TenantId == tenantIdVo && r.Id == roleId, cancellationToken);

        if (role is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure<IReadOnlyList<RolePermissionDto>>(Error.NotFound(
                PlatformErrorCodes.RoleNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.RoleNotFound)));
        }

        try
        {
            role.EnsureMutable();
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure<IReadOnlyList<RolePermissionDto>>(Error.Validation(ex.Code, ex.Message));
        }

        var tenantPlan = await _db.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.PlanCode)
            .SingleOrDefaultAsync(cancellationToken) ?? "starter";

        var requestedInputs = request.Permissions ?? Array.Empty<RolePermissionGrantInput>();
        var parsedRequests = new Dictionary<string, FieldScope>(StringComparer.Ordinal);
        foreach (var item in requestedInputs)
        {
            if (string.IsNullOrWhiteSpace(item.PermissionCode))
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<IReadOnlyList<RolePermissionDto>>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    "PermissionCode is required."));
            }

            if (!FieldScopeExtensions.TryParseFieldScope(item.FieldScope, out var parsedScope))
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<IReadOnlyList<RolePermissionDto>>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    $"Invalid fieldScope '{item.FieldScope}'. Allowed values: 'all', 'own'."));
            }

            parsedRequests[item.PermissionCode.Trim()] = parsedScope;
        }

        // Load existing grants with permission metadata
        var existingRows = await (
            from rp in _db.RolePermissions
            join p in _db.Permissions on rp.PermissionId equals p.Id
            where rp.TenantId == tenantIdVo && rp.RoleId == roleId
            select new { Grant = rp, Permission = p }
        ).ToListAsync(cancellationToken);

        var existingByCode = existingRows.ToDictionary(x => x.Permission.Code, StringComparer.Ordinal);

        // Resolve requested permissions from global catalogue
        var requestedCodes = parsedRequests.Keys.ToArray();
        var catalogPerms = await _db.Permissions
            .AsNoTracking()
            .Where(p => requestedCodes.Contains(p.Code))
            .ToDictionaryAsync(p => p.Code, StringComparer.Ordinal, cancellationToken);

        foreach (var code in requestedCodes)
        {
            if (!catalogPerms.TryGetValue(code, out var perm))
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<IReadOnlyList<RolePermissionDto>>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    $"Permission code '{code}' does not exist."));
            }

            // Reject newly granting a deprecated permission (Plan §14.2)
            if (perm.IsDeprecated && !existingByCode.ContainsKey(code))
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<IReadOnlyList<RolePermissionDto>>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    $"Deprecated permission '{code}' cannot be newly granted."));
            }

            // BR-PLT-14: min_plan check
            if (!IsPlanSufficient(tenantPlan, perm.MinPlan))
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<IReadOnlyList<RolePermissionDto>>(Error.Validation(
                    PlatformErrorCodes.PermissionPlanBlocked,
                    $"Permission '{code}' requires plan '{perm.MinPlan}' (tenant plan is '{tenantPlan}')."));
            }

            // BR-PLT-14: custom role cannot newly acquire platform.role.manage (only allowed if cloned from tenant_admin)
            if (string.Equals(code, RoleManagePermission, StringComparison.Ordinal) && !existingByCode.ContainsKey(code))
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<IReadOnlyList<RolePermissionDto>>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    "Custom roles cannot be granted 'platform.role.manage' unless cloned from 'tenant_admin'."));
            }
        }

        // No-op detection
        var isIdentical = existingByCode.Count == parsedRequests.Count
            && parsedRequests.All(kv =>
                existingByCode.TryGetValue(kv.Key, out var ex) && ex.Grant.FieldScope == kv.Value);

        if (isIdentical)
        {
            await transaction.CommitAsync(cancellationToken);
            var unchanged = await LoadRolePermissionsAsync(tenantIdVo, roleId, cancellationToken);
            return Result.Success(unchanged);
        }

        // BR-PLT-16: Sensitive permission additions, removals, or scope changes require a reason
        var sensitiveTouched = false;
        foreach (var (code, scopeValue) in parsedRequests)
        {
            var perm = catalogPerms[code];
            if (perm.IsSensitive && (!existingByCode.TryGetValue(code, out var ex) || ex.Grant.FieldScope != scopeValue))
            {
                sensitiveTouched = true;
                break;
            }
        }

        if (!sensitiveTouched)
        {
            foreach (var ex in existingRows)
            {
                if (ex.Permission.IsSensitive && !parsedRequests.ContainsKey(ex.Permission.Code))
                {
                    sensitiveTouched = true;
                    break;
                }
            }
        }

        if (sensitiveTouched && string.IsNullOrWhiteSpace(request.Reason))
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure<IReadOnlyList<RolePermissionDto>>(Error.Validation(
                PlatformErrorCodes.SensitiveReasonRequired,
                PlatformErrorCodes.English(PlatformErrorCodes.SensitiveReasonRequired)));
        }

        var beforeSnapshot = JsonSerializer.Serialize(existingRows
            .OrderBy(x => x.Permission.Code, StringComparer.Ordinal)
            .Select(x => new { permission_code = x.Permission.Code, field_scope = x.Grant.FieldScope.ToDbValue() }));

        var now = _clock.UtcNow;

        // Identify qualifying sensitive grants or scope expansions (own -> all) BEFORE mutating tracked entities
        var sensitiveGrantedCodes = parsedRequests
            .Where(kv =>
            {
                var perm = catalogPerms[kv.Key];
                if (!perm.IsSensitive)
                {
                    return false;
                }

                if (!existingByCode.TryGetValue(kv.Key, out var existing))
                {
                    return true;
                }

                return existing.Grant.FieldScope == FieldScope.Own && kv.Value == FieldScope.All;
            })
            .Select(kv => kv.Key)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();

        // Remove omitted grants
        foreach (var ex in existingRows)
        {
            if (!parsedRequests.ContainsKey(ex.Permission.Code))
            {
                _db.RolePermissions.Remove(ex.Grant);
            }
        }

        // Add or update requested grants
        foreach (var (code, targetScope) in parsedRequests)
        {
            if (existingByCode.TryGetValue(code, out var ex))
            {
                ex.Grant.UpdateFieldScope(targetScope);
            }
            else
            {
                _db.RolePermissions.Add(RolePermission.Create(
                    Guid.NewGuid(),
                    tenantIdVo,
                    roleId,
                    catalogPerms[code].Id,
                    targetScope,
                    now));
            }
        }

        Guid? correlationId = null;
        if (sensitiveGrantedCodes.Length > 0)
        {
            correlationId = await StageSensitiveGrantOutboxEventAsync(
                tenantId,
                tenantIdVo,
                actorId,
                role,
                sensitiveGrantedCodes,
                now,
                cancellationToken);
        }

        var afterSnapshot = JsonSerializer.Serialize(parsedRequests
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => new { permission_code = kv.Key, field_scope = kv.Value.ToDbValue() }));

        await _auditLog.WriteAsync(
            _db.Database.GetDbConnection(),
            transaction.GetDbTransaction(),
            new AuditEntry(
                TenantId: tenantId,
                UserId: actorId,
                EntityType: "role",
                EntityId: roleId,
                Action: AuditActionPermissionChange,
                Before: beforeSnapshot,
                After: afterSnapshot,
                Reason: request.Reason?.Trim(),
                CorrelationId: correlationId),
            cancellationToken);

        await _db.SaveChangesAsync(cancellationToken);
        await BumpTenantPermissionsVersionAsync(tenantId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        _authContext.InvalidateTenantCache(tenantId);

        var updated = await LoadRolePermissionsAsync(tenantIdVo, roleId, cancellationToken);
        return Result.Success(updated);
    }

    public async Task<Result<IReadOnlyList<RoleLimitDto>>> GetRoleLimitsAsync(
        Guid tenantId,
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        var exists = await _db.Roles
            .AsNoTracking()
            .AnyAsync(r => r.TenantId == tenantIdVo && r.Id == roleId, cancellationToken);

        if (!exists)
        {
            return Result.Failure<IReadOnlyList<RoleLimitDto>>(Error.NotFound(
                PlatformErrorCodes.RoleNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.RoleNotFound)));
        }

        var limits = await LoadRoleLimitsAsync(tenantIdVo, roleId, cancellationToken);
        return Result.Success(limits);
    }

    public async Task<Result<IReadOnlyList<RoleLimitDto>>> SetRoleLimitsAsync(
        Guid tenantId,
        Guid actorId,
        Guid roleId,
        SetRoleLimitsRequest request,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var role = await _db.Roles
            .FirstOrDefaultAsync(r => r.TenantId == tenantIdVo && r.Id == roleId, cancellationToken);

        if (role is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure<IReadOnlyList<RoleLimitDto>>(Error.NotFound(
                PlatformErrorCodes.RoleNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.RoleNotFound)));
        }

        // BR-PLT-14: System role limits are immutable
        try
        {
            role.EnsureMutable();
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure<IReadOnlyList<RoleLimitDto>>(Error.Validation(ex.Code, ex.Message));
        }

        var baseCurrency = await _db.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.BaseCurrency)
            .SingleOrDefaultAsync(cancellationToken) ?? "EGP";

        var requestedInputs = request.Limits ?? Array.Empty<RoleLimitInput>();
        var desiredLimits = new Dictionary<string, (decimal MaxAmount, bool IsUnlimited, string Currency)>(StringComparer.Ordinal);
        foreach (var item in requestedInputs)
        {
            if (string.IsNullOrWhiteSpace(item.RecordType))
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<IReadOnlyList<RoleLimitDto>>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    "RecordType is required."));
            }

            if (item.MaxAmount < 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<IReadOnlyList<RoleLimitDto>>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    "Limit maxAmount must be >= 0."));
            }

            var currency = (item.Currency ?? string.Empty).Trim().ToUpperInvariant();
            if (!string.Equals(currency, baseCurrency, StringComparison.OrdinalIgnoreCase))
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<IReadOnlyList<RoleLimitDto>>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    $"Limit currency '{currency}' must match tenant base currency '{baseCurrency}' (BR-PLT-19)."));
            }

            desiredLimits[item.RecordType.Trim()] = (item.MaxAmount, item.IsUnlimited, currency);
        }

        var existingLimits = await _db.RoleLimits
            .Where(rl => rl.TenantId == tenantIdVo && rl.RoleId == roleId)
            .ToListAsync(cancellationToken);

        var existingByType = existingLimits.ToDictionary(rl => rl.RecordType, StringComparer.Ordinal);

        // No-op detection
        var isIdentical = existingByType.Count == desiredLimits.Count
            && desiredLimits.All(kv =>
                existingByType.TryGetValue(kv.Key, out var ex)
                && ex.MaxAmount == kv.Value.MaxAmount
                && ex.IsUnlimited == kv.Value.IsUnlimited
                && string.Equals(ex.Currency, kv.Value.Currency, StringComparison.OrdinalIgnoreCase));

        if (isIdentical)
        {
            await transaction.CommitAsync(cancellationToken);
            var unchanged = await LoadRoleLimitsAsync(tenantIdVo, roleId, cancellationToken);
            return Result.Success(unchanged);
        }

        var beforeSnapshot = JsonSerializer.Serialize(existingLimits
            .OrderBy(l => l.RecordType, StringComparer.Ordinal)
            .Select(l => new { record_type = l.RecordType, max_amount = l.MaxAmount, is_unlimited = l.IsUnlimited, currency = l.Currency }));

        _db.RoleLimits.RemoveRange(existingLimits);
        foreach (var (recordType, val) in desiredLimits)
        {
            _db.RoleLimits.Add(RoleLimit.Create(
                Guid.NewGuid(),
                tenantIdVo,
                roleId,
                recordType,
                val.MaxAmount,
                val.IsUnlimited,
                val.Currency));
        }

        await _db.SaveChangesAsync(cancellationToken);
        await BumpTenantPermissionsVersionAsync(tenantId, cancellationToken);

        var afterSnapshot = JsonSerializer.Serialize(desiredLimits
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => new { record_type = kv.Key, max_amount = kv.Value.MaxAmount, is_unlimited = kv.Value.IsUnlimited, currency = kv.Value.Currency }));

        await _auditLog.WriteAsync(
            _db.Database.GetDbConnection(),
            transaction.GetDbTransaction(),
            new AuditEntry(
                TenantId: tenantId,
                UserId: actorId,
                EntityType: "role",
                EntityId: roleId,
                Action: AuditActionUpdate,
                Before: beforeSnapshot,
                After: afterSnapshot),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        _authContext.InvalidateTenantCache(tenantId);

        var updated = await LoadRoleLimitsAsync(tenantIdVo, roleId, cancellationToken);
        return Result.Success(updated);
    }

    public async Task<Result<IReadOnlyList<UserRoleAssignmentDto>>> GetUserRolesAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        var userExists = await _db.Users
            .AsNoTracking()
            .AnyAsync(u => u.TenantId == tenantIdVo && u.Id == userId, cancellationToken);

        if (!userExists)
        {
            return Result.Failure<IReadOnlyList<UserRoleAssignmentDto>>(Error.NotFound(
                PlatformErrorCodes.RoleNotFound,
                "User was not found."));
        }

        var assignments = await LoadUserRolesAsync(tenantIdVo, userId, cancellationToken);
        return Result.Success(assignments);
    }

    public async Task<Result<IReadOnlyList<UserRoleAssignmentDto>>> AssignUserRolesAsync(
        Guid tenantId,
        Guid actorId,
        Guid targetUserId,
        AssignUserRolesRequest request,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        var requestedInputs = request.Roles ?? Array.Empty<UserRoleAssignmentInput>();
        var desiredByCode = new Dictionary<string, (DateOnly? ValidFrom, DateOnly? ValidTo)>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in requestedInputs)
        {
            if (string.IsNullOrWhiteSpace(item.RoleCode))
            {
                return Result.Failure<IReadOnlyList<UserRoleAssignmentDto>>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    "RoleCode is required."));
            }

            if (item.ValidFrom.HasValue && item.ValidTo.HasValue && item.ValidTo.Value < item.ValidFrom.Value)
            {
                return Result.Failure<IReadOnlyList<UserRoleAssignmentDto>>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    "validTo must be greater than or equal to validFrom."));
            }

            desiredByCode[item.RoleCode.Trim().ToLowerInvariant()] = (item.ValidFrom, item.ValidTo);
        }

        // Step 1: Begin explicit database transaction (TenantTransactionInterceptor sets local app.tenant_id)
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        // Verify target user exists in this tenant
        var targetUser = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.TenantId == tenantIdVo && u.Id == targetUserId, cancellationToken);

        if (targetUser is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure<IReadOnlyList<UserRoleAssignmentDto>>(Error.NotFound(
                PlatformErrorCodes.RoleNotFound,
                "Target user was not found."));
        }

        // Step 2: Acquire exclusive row lock on the tenant's tenant_admin role tuple.
        // IgnoreQueryFilters() prevents EF Core subquery wrapping; explicit tenant_id predicate + RLS enforce isolation.
        var lockedAdminRole = await _db.Roles
            .FromSqlInterpolated($"SELECT * FROM platform.roles WHERE tenant_id = {tenantId} AND code = 'tenant_admin' FOR UPDATE")
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(cancellationToken);

        // Fail-closed guard: never bypass last-admin protection if tenant_admin system role is missing
        if (lockedAdminRole is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure<IReadOnlyList<UserRoleAssignmentDto>>(Error.Validation(
                PlatformErrorCodes.SystemRoleMissing,
                PlatformErrorCodes.English(PlatformErrorCodes.SystemRoleMissing)));
        }

        // Resolve requested roles and enforce internal-audience boundary
        var requestedCodes = desiredByCode.Keys.ToArray();
        var resolvedRoles = await _db.Roles
            .AsNoTracking()
            .Where(r => r.TenantId == tenantIdVo && requestedCodes.Contains(r.Code))
            .ToDictionaryAsync(r => r.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);

        foreach (var code in requestedCodes)
        {
            if (!resolvedRoles.TryGetValue(code, out var role))
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<IReadOnlyList<UserRoleAssignmentDto>>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    $"Role '{code}' does not exist in this tenant."));
            }

            if (role.IsExternal)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<IReadOnlyList<UserRoleAssignmentDto>>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    $"External role '{code}' cannot be assigned to internal platform users."));
            }

            // Spec 01 §4.3 (platform.roles.is_assignable) / PLT-107 plan §5.3: a role flagged
            // is_assignable = false is not a valid assignment target.
            if (!role.IsAssignable)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<IReadOnlyList<UserRoleAssignmentDto>>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    $"Role '{code}' is not assignable."));
            }
        }

        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);

        // Step 3: Query active administrator count strictly AFTER acquiring the FOR UPDATE lock
        var activeAdminCount = await (
            from ur in _db.UserRoles
            join u in _db.Users on new { ur.TenantId, ur.UserId } equals new { u.TenantId, UserId = u.Id }
            where ur.TenantId == tenantIdVo
               && ur.RoleId == lockedAdminRole.Id
               && u.Status == UserStatus.Active
               && (ur.ValidFrom == null || ur.ValidFrom <= today)
               && (ur.ValidTo == null || ur.ValidTo >= today)
            select ur
        ).CountAsync(cancellationToken);

        // Step 4: Evaluate target user's current active admin status strictly AFTER acquiring the lock
        var currentlyActiveAdmin = await (
            from ur in _db.UserRoles
            join u in _db.Users on new { ur.TenantId, ur.UserId } equals new { u.TenantId, UserId = u.Id }
            where ur.TenantId == tenantIdVo
               && ur.UserId == targetUserId
               && ur.RoleId == lockedAdminRole.Id
               && u.Status == UserStatus.Active
               && (ur.ValidFrom == null || ur.ValidFrom <= today)
               && (ur.ValidTo == null || ur.ValidTo >= today)
            select ur
        ).AnyAsync(cancellationToken);

        var willBeActiveAdmin = targetUser.Status == UserStatus.Active
            && desiredByCode.TryGetValue(Role.TenantAdminCode, out var proposedAdminWindow)
            && (!proposedAdminWindow.ValidFrom.HasValue || proposedAdminWindow.ValidFrom.Value <= today)
            && (!proposedAdminWindow.ValidTo.HasValue || proposedAdminWindow.ValidTo.Value >= today);

        // Step 5: Enforce last-admin guard (covers both role removal AND validity-date narrowing)
        if (currentlyActiveAdmin && !willBeActiveAdmin && activeAdminCount <= 1)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result.Failure<IReadOnlyList<UserRoleAssignmentDto>>(Error.Validation(
                PlatformErrorCodes.LastTenantAdmin,
                PlatformErrorCodes.English(PlatformErrorCodes.LastTenantAdmin)));
        }

        // Load existing assignments for no-op detection and before-snapshot
        var existingAssignments = await (
            from ur in _db.UserRoles
            join r in _db.Roles on new { ur.TenantId, ur.RoleId } equals new { r.TenantId, RoleId = r.Id }
            where ur.TenantId == tenantIdVo && ur.UserId == targetUserId
            select new { Assignment = ur, RoleCode = r.Code }
        ).ToListAsync(cancellationToken);

        var existingByCode = existingAssignments.ToDictionary(x => x.RoleCode, StringComparer.OrdinalIgnoreCase);

        var isIdentical = existingByCode.Count == desiredByCode.Count
            && desiredByCode.All(kv =>
                existingByCode.TryGetValue(kv.Key, out var ex)
                && ex.Assignment.ValidFrom == kv.Value.ValidFrom
                && ex.Assignment.ValidTo == kv.Value.ValidTo);

        if (isIdentical)
        {
            await transaction.CommitAsync(cancellationToken);
            var unchanged = await LoadUserRolesAsync(tenantIdVo, targetUserId, cancellationToken);
            return Result.Success(unchanged);
        }

        var beforeSnapshot = JsonSerializer.Serialize(existingAssignments
            .OrderBy(x => x.RoleCode, StringComparer.Ordinal)
            .Select(x => new { role_code = x.RoleCode, valid_from = x.Assignment.ValidFrom, valid_to = x.Assignment.ValidTo }));

        // Step 6: Apply replacement assignment atomically
        _db.UserRoles.RemoveRange(existingAssignments.Select(x => x.Assignment));
        await _db.SaveChangesAsync(cancellationToken);

        var now = _clock.UtcNow;
        Guid? effectiveAssignedBy = actorId == Guid.Empty ? null : actorId;
        foreach (var (code, window) in desiredByCode)
        {
            _db.UserRoles.Add(UserRole.Create(
                Guid.NewGuid(),
                tenantIdVo,
                targetUserId,
                resolvedRoles[code].Id,
                window.ValidFrom,
                window.ValidTo,
                now,
                effectiveAssignedBy));
        }

        await _db.SaveChangesAsync(cancellationToken);

        // Step 7: Increment permissions_version inside the same transaction
        await BumpTenantPermissionsVersionAsync(tenantId, cancellationToken);

        // Step 8: Write immutable audit event on the same connection and transaction
        var afterSnapshot = JsonSerializer.Serialize(desiredByCode
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => new { role_code = kv.Key, valid_from = kv.Value.ValidFrom, valid_to = kv.Value.ValidTo }));

        await _auditLog.WriteAsync(
            _db.Database.GetDbConnection(),
            transaction.GetDbTransaction(),
            new AuditEntry(
                TenantId: tenantId,
                UserId: effectiveAssignedBy,
                EntityType: "user",
                EntityId: targetUserId,
                Action: AuditActionRoleChange,
                Before: beforeSnapshot,
                After: afterSnapshot),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        _authContext.InvalidateTenantCache(tenantId);

        var updated = await LoadUserRolesAsync(tenantIdVo, targetUserId, cancellationToken);
        return Result.Success(updated);
    }

    private async Task BumpTenantPermissionsVersionAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE platform.tenants SET permissions_version = permissions_version + 1 WHERE id = {tenantId}",
            cancellationToken);
    }

    private async Task<IReadOnlyList<RolePermissionDto>> LoadRolePermissionsAsync(
        TenantId tenantIdVo,
        Guid roleId,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from rp in _db.RolePermissions.AsNoTracking()
            join p in _db.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
            where rp.TenantId == tenantIdVo && rp.RoleId == roleId
            orderby p.Code
            select new { p.Code, p.NameAr, p.NameEn, p.Description, rp.FieldScope, p.IsSensitive, p.DeprecatedAt }
        ).ToListAsync(cancellationToken);

        return rows
            .Select(r => new RolePermissionDto(
                r.Code,
                r.NameAr,
                r.NameEn,
                r.Description,
                r.FieldScope.ToDbValue(),
                r.IsSensitive,
                r.DeprecatedAt))
            .ToList();
    }

    private async Task<IReadOnlyList<RoleLimitDto>> LoadRoleLimitsAsync(
        TenantId tenantIdVo,
        Guid roleId,
        CancellationToken cancellationToken)
    {
        return await _db.RoleLimits
            .AsNoTracking()
            .Where(rl => rl.TenantId == tenantIdVo && rl.RoleId == roleId)
            .OrderBy(rl => rl.RecordType)
            .Select(rl => new RoleLimitDto(rl.RecordType, rl.MaxAmount, rl.IsUnlimited, rl.Currency))
            .ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<UserRoleAssignmentDto>> LoadUserRolesAsync(
        TenantId tenantIdVo,
        Guid userId,
        CancellationToken cancellationToken)
    {
        return await (
            from ur in _db.UserRoles.AsNoTracking()
            join r in _db.Roles.AsNoTracking() on new { ur.TenantId, ur.RoleId } equals new { r.TenantId, RoleId = r.Id }
            where ur.TenantId == tenantIdVo && ur.UserId == userId
            orderby r.Code
            select new UserRoleAssignmentDto(
                r.Id,
                r.Code,
                r.NameAr,
                r.NameEn,
                r.Audience,
                ur.ValidFrom,
                ur.ValidTo,
                ur.AssignedAt,
                ur.AssignedBy)
        ).ToListAsync(cancellationToken);
    }

    private static RoleDetailDto MapRoleDetail(
        Role role,
        IReadOnlyList<RolePermissionDto> permissions,
        IReadOnlyList<RoleLimitDto> limits) =>
        new(
            role.Id,
            role.Code,
            role.NameAr,
            role.NameEn,
            role.Description,
            role.Kind,
            role.Audience,
            role.IsAssignable,
            permissions,
            limits,
            role.CreatedAt,
            role.UpdatedAt);

    private async Task<Guid?> StageSensitiveGrantOutboxEventAsync(
        Guid tenantId,
        TenantId tenantIdVo,
        Guid actorId,
        Role targetRole,
        IReadOnlyList<string> sensitivePermissionCodes,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var recipients = await SnapshotActiveTenantAdminsAsync(tenantIdVo, occurredAt, cancellationToken);
        if (recipients.Count == 0)
        {
            return null;
        }

        var eventId = Ids.New();
        var effectiveActorId = actorId == Guid.Empty ? (Guid?)null : actorId;

        var payload = new SensitivePermissionGrantedEvent(
            IntentId: eventId,
            RoleId: targetRole.Id,
            RoleCode: targetRole.Code,
            RoleNameAr: targetRole.NameAr,
            RoleNameEn: targetRole.NameEn,
            PermissionCodes: sensitivePermissionCodes,
            Recipients: recipients);

        var envelope = new EventEnvelope<SensitivePermissionGrantedEvent>(
            EventId: eventId,
            Type: SensitivePermissionGrantedEvent.EventTypeName,
            OccurredAt: occurredAt,
            TenantId: tenantId,
            ProjectId: null,
            ActorId: effectiveActorId,
            CorrelationId: eventId,
            CausationId: null,
            Payload: payload);

        _outbox.Publish(envelope);
        return eventId;
    }

    private async Task<IReadOnlyList<SensitiveGrantRecipientSnapshot>> SnapshotActiveTenantAdminsAsync(
        TenantId tenantIdVo,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(nowUtc.UtcDateTime);

        var rows = await (
            from ur in _db.UserRoles.AsNoTracking()
            join r in _db.Roles.AsNoTracking() on new { ur.TenantId, ur.RoleId } equals new { r.TenantId, RoleId = r.Id }
            join u in _db.Users.AsNoTracking() on new { ur.TenantId, ur.UserId } equals new { u.TenantId, UserId = u.Id }
            where ur.TenantId == tenantIdVo
               && r.Code == Role.TenantAdminCode
               && r.Kind == Role.KindSystem
               && r.Audience == Role.AudienceInternal
               && u.Status == UserStatus.Active
               && (ur.ValidFrom == null || ur.ValidFrom <= today)
               && (ur.ValidTo == null || ur.ValidTo >= today)
            orderby u.Id
            select new { u.Id, u.Locale }
        ).ToListAsync(cancellationToken);

        return rows
            .DistinctBy(x => x.Id)
            .Select(x => new SensitiveGrantRecipientSnapshot(
                x.Id,
                string.Equals(x.Locale?.Trim(), "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar"))
            .ToArray();
    }

    private static bool IsPlanSufficient(string tenantPlan, string requiredPlan) =>
        PlanRank(tenantPlan) >= PlanRank(requiredPlan);

    private static int PlanRank(string plan) => (plan ?? "starter").Trim().ToLowerInvariant() switch
    {
        "starter" => 1,
        "growth" => 2,
        "enterprise" => 3,
        _ => 1
    };
}
