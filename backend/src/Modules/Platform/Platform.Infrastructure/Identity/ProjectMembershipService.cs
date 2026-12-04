using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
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
/// Application service for project membership lifecycle management (<c>platform.project_members</c>,
/// Spec 01 §4.3, §7.3, §8.2, BR-PLT-10/11/12/13).
/// </summary>
public sealed class ProjectMembershipService : IProjectMembershipService
{
    private const string AuditEntityType = "project_member";
    private const string AuditActionCreate = "create";
    private const string AuditActionUpdate = "update";
    private const string AuditActionReactivate = "reactivate";
    private const string AuditActionDelete = "delete";
    private const string ProjectFkConstraintName = "fk_project_members_projects_tenant_id_project_id";
    private const string UniqueMembershipIndexName = "uq_project_members_tenant_project_user";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly PlatformDbContext _db;
    private readonly IAuditLog _auditLog;
    private readonly IAuthorizationContext _authContext;
    private readonly ITenantSetter _tenantSetter;
    private readonly IClock _clock;

    public ProjectMembershipService(
        PlatformDbContext db,
        IAuditLog auditLog,
        IAuthorizationContext authContext,
        ITenantSetter tenantSetter,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(authContext);
        ArgumentNullException.ThrowIfNull(tenantSetter);
        ArgumentNullException.ThrowIfNull(clock);

        _db = db;
        _auditLog = auditLog;
        _authContext = authContext;
        _tenantSetter = tenantSetter;
        _clock = clock;
    }

    public async Task<IReadOnlyList<ProjectMemberResponse>> ListMembersAsync(
        Guid tenantId,
        Guid projectId,
        bool includeEnded = false,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        var tenantToday = await GetTenantTodayAsync(tenantId, cancellationToken).ConfigureAwait(false);

        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        var query =
            from pm in _db.ProjectMembers.AsNoTracking()
            join u in _db.Users.AsNoTracking() on new { pm.TenantId, pm.UserId } equals new { u.TenantId, UserId = u.Id }
            where pm.TenantId == tenantIdVo && pm.ProjectId == projectId
            select new { Member = pm, u.Email, u.FullNameAr, u.FullNameEn };

        if (!includeEnded)
        {
            query = query.Where(x => x.Member.EndedOn == null || x.Member.EndedOn >= tenantToday);
        }

        var rows = await query
            .OrderBy(x => x.Member.AddedAt)
            .ThenBy(x => x.Member.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Select(x => MapResponse(x.Member, x.Email, x.FullNameAr, x.FullNameEn, tenantToday))
            .ToArray();
    }

    public async Task<Result<ProjectMemberResponse>> AddMemberAsync(
        Guid tenantId,
        Guid projectId,
        Guid actorId,
        AddProjectMemberRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || request.UserId == Guid.Empty || projectId == Guid.Empty)
        {
            return Result.Failure<ProjectMemberResponse>(ValidationError("Valid projectId and userId are required."));
        }

        var tenantIdVo = TenantId.From(tenantId);
        var tenantToday = await GetTenantTodayAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var nowUtc = _clock.UtcNow;

        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        // Validate target user exists and is active in this tenant
        var targetUser = await _db.Users
            .AsNoTracking()
            .Where(u => u.TenantId == tenantIdVo && u.Id == request.UserId && u.Status == UserStatus.Active)
            .Select(u => new { u.Id, u.Email, u.FullNameAr, u.FullNameEn })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (targetUser is null)
        {
            return Result.Failure<ProjectMemberResponse>(NotFoundError());
        }

        // Normalize and validate role codes + limits
        string[] normalizedRoleCodes;
        string normalizedLimitsJson;
        try
        {
            normalizedRoleCodes = ProjectMember.NormalizeRoleCodes(request.RoleCodes);
            normalizedLimitsJson = SerializeLimits(request.Limits);
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<ProjectMemberResponse>(ValidationError(ex.Message));
        }

        if (normalizedRoleCodes.Length > 0)
        {
            var validRoleCheck = await ValidateRoleCodesExistInTenantAsync(
                tenantIdVo, normalizedRoleCodes, cancellationToken).ConfigureAwait(false);
            if (validRoleCheck.IsFailure)
            {
                return Result.Failure<ProjectMemberResponse>(validRoleCheck.Error);
            }
        }

        // Existing membership (including ended) must return 409 platform.member_exists
        var exists = await _db.ProjectMembers
            .AsNoTracking()
            .AnyAsync(
                pm => pm.TenantId == tenantIdVo && pm.ProjectId == projectId && pm.UserId == request.UserId,
                cancellationToken)
            .ConfigureAwait(false);

        if (exists)
        {
            return Result.Failure<ProjectMemberResponse>(MemberExistsError());
        }

        ProjectMember member;
        try
        {
            member = ProjectMember.Create(
                id: Ids.New(),
                tenantId: tenantIdVo,
                projectId: projectId,
                userId: request.UserId,
                roleCodes: normalizedRoleCodes,
                limitsJson: normalizedLimitsJson,
                canSeeCosts: request.CanSeeCosts,
                addedBy: actorId,
                nowUtc: nowUtc,
                endedOn: request.EndedOn);
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<ProjectMemberResponse>(ValidationError(ex.Message));
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _db.ProjectMembers.Add(member);
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            await BumpTenantPermissionsVersionAsync(tenantId, cancellationToken).ConfigureAwait(false);

            await _auditLog.WriteAsync(
                _db.Database.GetDbConnection(),
                transaction.GetDbTransaction(),
                new AuditEntry(
                    TenantId: tenantId,
                    UserId: actorId == Guid.Empty ? null : actorId,
                    EntityType: AuditEntityType,
                    EntityId: member.Id,
                    Action: AuditActionCreate,
                    Before: null,
                    After: SerializeAuditSnapshot(member)),
                cancellationToken).ConfigureAwait(false);

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex, UniqueMembershipIndexName))
        {
            _db.Entry(member).State = EntityState.Detached;
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ProjectMemberResponse>(MemberExistsError());
        }
        catch (DbUpdateException ex) when (IsForeignKeyViolation(ex, ProjectFkConstraintName))
        {
            _db.Entry(member).State = EntityState.Detached;
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<ProjectMemberResponse>(NotFoundError());
        }

        _authContext.InvalidateTenantCache(tenantId);

        return Result.Success(MapResponse(
            member,
            targetUser.Email,
            targetUser.FullNameAr,
            targetUser.FullNameEn,
            tenantToday));
    }

    public async Task<Result<ProjectMemberResponse>> UpdateMemberAsync(
        Guid tenantId,
        Guid projectId,
        Guid targetUserId,
        Guid actorId,
        UpdateProjectMemberRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || projectId == Guid.Empty || targetUserId == Guid.Empty)
        {
            return Result.Failure<ProjectMemberResponse>(ValidationError("Valid projectId and userId are required."));
        }

        var tenantIdVo = TenantId.From(tenantId);
        var tenantToday = await GetTenantTodayAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var nowUtc = _clock.UtcNow;

        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        var member = await _db.ProjectMembers
            .FirstOrDefaultAsync(
                pm => pm.TenantId == tenantIdVo && pm.ProjectId == projectId && pm.UserId == targetUserId,
                cancellationToken)
            .ConfigureAwait(false);

        if (member is null)
        {
            return Result.Failure<ProjectMemberResponse>(NotFoundError());
        }

        string[]? normalizedRoleCodes = null;
        string? normalizedLimitsJson = null;
        try
        {
            if (request.HasRoleCodes)
            {
                normalizedRoleCodes = ProjectMember.NormalizeRoleCodes(request.RoleCodes);
            }

            if (request.HasLimits)
            {
                normalizedLimitsJson = SerializeLimits(request.Limits);
            }
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<ProjectMemberResponse>(ValidationError(ex.Message));
        }

        if (request.HasRoleCodes && normalizedRoleCodes is { Length: > 0 })
        {
            var validRoleCheck = await ValidateRoleCodesExistInTenantAsync(
                tenantIdVo, normalizedRoleCodes, cancellationToken).ConfigureAwait(false);
            if (validRoleCheck.IsFailure)
            {
                return Result.Failure<ProjectMemberResponse>(validRoleCheck.Error);
            }
        }

        var wasActive = member.IsActiveOn(tenantToday);
        var beforeSnapshot = SerializeAuditSnapshot(member);

        try
        {
            member.Update(
                roleCodes: normalizedRoleCodes,
                hasRoleCodes: request.HasRoleCodes,
                limitsJson: normalizedLimitsJson,
                hasLimits: request.HasLimits,
                canSeeCosts: request.CanSeeCosts,
                hasCanSeeCosts: request.HasCanSeeCosts,
                endedOn: request.EndedOn,
                hasEndedOn: request.HasEndedOn,
                nowUtc: nowUtc);
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<ProjectMemberResponse>(ValidationError(ex.Message));
        }

        var isActiveNow = member.IsActiveOn(tenantToday);
        var auditAction = !wasActive && isActiveNow ? AuditActionReactivate : AuditActionUpdate;

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await BumpTenantPermissionsVersionAsync(tenantId, cancellationToken).ConfigureAwait(false);

        await _auditLog.WriteAsync(
            _db.Database.GetDbConnection(),
            transaction.GetDbTransaction(),
            new AuditEntry(
                TenantId: tenantId,
                UserId: actorId == Guid.Empty ? null : actorId,
                EntityType: AuditEntityType,
                EntityId: member.Id,
                Action: auditAction,
                Before: beforeSnapshot,
                After: SerializeAuditSnapshot(member)),
            cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        _authContext.InvalidateTenantCache(tenantId);

        var targetUser = await _db.Users
            .AsNoTracking()
            .Where(u => u.TenantId == tenantIdVo && u.Id == targetUserId)
            .Select(u => new { u.Email, u.FullNameAr, u.FullNameEn })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return Result.Success(MapResponse(
            member,
            targetUser?.Email,
            targetUser?.FullNameAr,
            targetUser?.FullNameEn,
            tenantToday));
    }

    public async Task<Result> EndMemberAsync(
        Guid tenantId,
        Guid projectId,
        Guid targetUserId,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty || targetUserId == Guid.Empty)
        {
            return Result.Failure(NotFoundError());
        }

        var tenantIdVo = TenantId.From(tenantId);
        var tenantToday = await GetTenantTodayAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var nowUtc = _clock.UtcNow;

        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        var member = await _db.ProjectMembers
            .FirstOrDefaultAsync(
                pm => pm.TenantId == tenantIdVo && pm.ProjectId == projectId && pm.UserId == targetUserId,
                cancellationToken)
            .ConfigureAwait(false);

        if (member is null)
        {
            return Result.Failure(NotFoundError());
        }

        // Idempotent DELETE: if membership already ended before tenantToday, preserve its
        // historical ended_on without redundant audit entries, permissions_version bump, or cache invalidation.
        if (member.EndedOn.HasValue && member.EndedOn.Value < tenantToday)
        {
            return Result.Success();
        }

        var beforeSnapshot = SerializeAuditSnapshot(member);

        // User-approved immediate revocation semantics:
        // Active rule is `ended_on IS NULL OR ended_on >= today`, so setting ended_on = tenantToday.AddDays(-1)
        // revokes project access immediately while preserving membership history.
        var immediateRevocationDate = tenantToday.AddDays(-1);
        member.EndMembership(immediateRevocationDate, nowUtc);

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await BumpTenantPermissionsVersionAsync(tenantId, cancellationToken).ConfigureAwait(false);

        await _auditLog.WriteAsync(
            _db.Database.GetDbConnection(),
            transaction.GetDbTransaction(),
            new AuditEntry(
                TenantId: tenantId,
                UserId: actorId == Guid.Empty ? null : actorId,
                EntityType: AuditEntityType,
                EntityId: member.Id,
                Action: AuditActionDelete,
                Before: beforeSnapshot,
                After: SerializeAuditSnapshot(member)),
            cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        _authContext.InvalidateTenantCache(tenantId);

        return Result.Success();
    }

    public async Task SeedProjectCreatorAsync(
        Guid tenantId,
        Guid projectId,
        Guid creatorUserId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || projectId == Guid.Empty || creatorUserId == Guid.Empty)
        {
            return;
        }

        var tenantIdVo = TenantId.From(tenantId);
        var nowUtc = _clock.UtcNow;

        using var scope = _tenantSetter.BeginScope(tenantIdVo);

        // Idempotency check (Spec 01 §8.2: unique(project_id, user_id) upsert)
        var alreadyExists = await _db.ProjectMembers
            .AsNoTracking()
            .AnyAsync(
                pm => pm.TenantId == tenantIdVo && pm.ProjectId == projectId && pm.UserId == creatorUserId,
                cancellationToken)
            .ConfigureAwait(false);

        if (alreadyExists)
        {
            return;
        }

        var member = ProjectMember.Create(
            id: Ids.New(),
            tenantId: tenantIdVo,
            projectId: projectId,
            userId: creatorUserId,
            roleCodes: [ProjectMember.DefaultCreatorRoleCode],
            limitsJson: ProjectMember.EmptyLimitsJson,
            canSeeCosts: null,
            addedBy: creatorUserId,
            nowUtc: nowUtc,
            endedOn: null);

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _db.ProjectMembers.Add(member);
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await BumpTenantPermissionsVersionAsync(tenantId, cancellationToken).ConfigureAwait(false);

            await _auditLog.WriteAsync(
                _db.Database.GetDbConnection(),
                transaction.GetDbTransaction(),
                new AuditEntry(
                    TenantId: tenantId,
                    UserId: creatorUserId,
                    EntityType: AuditEntityType,
                    EntityId: member.Id,
                    Action: AuditActionCreate,
                    Before: null,
                    After: SerializeAuditSnapshot(member)),
                cancellationToken).ConfigureAwait(false);

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex, UniqueMembershipIndexName))
        {
            // Concurrent delivery of the same core.project.created.v1 event — idempotent no-op
            _db.Entry(member).State = EntityState.Detached;
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        _authContext.InvalidateTenantCache(tenantId);
    }

    private async Task<DateOnly> GetTenantTodayAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var tenantTimeZone = await _db.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.TimeZone)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return TenantTimeZoneHelper.GetTenantToday(_clock, tenantTimeZone);
    }

    private async Task<Result> ValidateRoleCodesExistInTenantAsync(
        TenantId tenantIdVo,
        string[] roleCodes,
        CancellationToken cancellationToken)
    {
        var existingCodes = await _db.Roles
            .AsNoTracking()
            .Where(r => r.TenantId == tenantIdVo && roleCodes.Contains(r.Code))
            .Select(r => r.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var existingSet = new HashSet<string>(existingCodes, StringComparer.OrdinalIgnoreCase);
        var missing = roleCodes.Where(c => !existingSet.Contains(c)).ToArray();
        if (missing.Length > 0)
        {
            return Result.Failure(ValidationError($"Unknown role code(s): {string.Join(", ", missing)}."));
        }

        return Result.Success();
    }

    private async Task BumpTenantPermissionsVersionAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE platform.tenants SET permissions_version = permissions_version + 1 WHERE id = {tenantId}",
            cancellationToken).ConfigureAwait(false);
    }

    private static string SerializeLimits(IReadOnlyDictionary<string, ProjectMemberLimitDto>? limits)
    {
        if (limits is null || limits.Count == 0)
        {
            return ProjectMember.EmptyLimitsJson;
        }

        var rawJson = JsonSerializer.Serialize(limits, JsonOptions);
        return ProjectMember.NormalizeLimitsJson(rawJson);
    }

    private static string SerializeAuditSnapshot(ProjectMember member) =>
        JsonSerializer.Serialize(new
        {
            id = member.Id,
            projectId = member.ProjectId,
            userId = member.UserId,
            roleCodes = member.RoleCodes,
            limits = member.ParseLimits(),
            canSeeCosts = member.CanSeeCosts,
            addedBy = member.AddedBy,
            addedAt = member.AddedAt,
            endedOn = member.EndedOn
        }, JsonOptions);

    private static ProjectMemberResponse MapResponse(
        ProjectMember member,
        string? email,
        string? fullNameAr,
        string? fullNameEn,
        DateOnly tenantToday)
    {
        var limits = member.ParseLimits()
            .ToDictionary(
                kv => kv.Key,
                kv => new ProjectMemberLimitDto(kv.Value.MaxAmount, kv.Value.Currency),
                StringComparer.Ordinal);

        return new ProjectMemberResponse(
            Id: member.Id,
            ProjectId: member.ProjectId,
            UserId: member.UserId,
            Email: email,
            FullNameAr: fullNameAr,
            FullNameEn: fullNameEn,
            RoleCodes: member.RoleCodes,
            Limits: limits,
            CanSeeCosts: member.CanSeeCosts,
            AddedBy: member.AddedBy,
            AddedAt: member.AddedAt,
            EndedOn: member.EndedOn,
            IsActive: member.IsActiveOn(tenantToday),
            CreatedAt: member.CreatedAt,
            UpdatedAt: member.UpdatedAt);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex, string constraintName) =>
        ex.InnerException is PostgresException pg
        && pg.SqlState == PostgresErrorCodes.UniqueViolation
        && (string.IsNullOrEmpty(pg.ConstraintName)
            || string.Equals(pg.ConstraintName, constraintName, StringComparison.OrdinalIgnoreCase));

    private static bool IsForeignKeyViolation(DbUpdateException ex, string constraintName) =>
        ex.InnerException is PostgresException pg
        && pg.SqlState == PostgresErrorCodes.ForeignKeyViolation
        && string.Equals(pg.ConstraintName, constraintName, StringComparison.OrdinalIgnoreCase);

    private static Error NotFoundError() =>
        Error.NotFound(
            PlatformErrorCodes.NotFound,
            PlatformErrorCodes.English(PlatformErrorCodes.NotFound));

    private static Error MemberExistsError() =>
        Error.Conflict(
            PlatformErrorCodes.MemberExists,
            PlatformErrorCodes.English(PlatformErrorCodes.MemberExists));

    private static Error ValidationError(string detail) =>
        Error.Validation(PlatformErrorCodes.ValidationFailed, detail);
}
