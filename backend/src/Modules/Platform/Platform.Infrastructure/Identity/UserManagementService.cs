using System.Data;
using System.Net;
using System.Net.Mail;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Notifications;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// Tenant-scoped employee invitation and user listing service (Spec 01 §7.2, BR-PLT-08, PLT-111).
/// Strictly derives tenant ownership from the authenticated tenant context and never trusts caller-supplied tenant IDs.
/// </summary>
public sealed class UserManagementService(
    PlatformDbContext db,
    ITenantSetter tenantSetter,
    IAuditLog auditLog,
    IOutbox outbox,
    IEmailSender emailSender,
    IAuthorizationContext authContext,
    IClock clock,
    IOptions<InvitationOptions>? invitationOptions = null)
    : IUserManagementService
{
    private const string UniqueEmailConstraint = "ix_users_email";
    private const string ProjectFkConstraint = "fk_project_members_projects_tenant_id_project_id";

    public async Task<IReadOnlyList<UserListItemDto>> ListUsersAsync(
        Guid tenantId,
        string? status = null,
        string? roleCode = null,
        Guid? projectId = null,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = tenantSetter.BeginScope(tenantIdVo);

        var query = db.Users
            .AsNoTracking()
            .Where(u => u.TenantId == tenantIdVo);

        if (!string.IsNullOrWhiteSpace(status)
            && Enum.TryParse<UserStatus>(status.Trim(), ignoreCase: true, out var parsedStatus))
        {
            query = query.Where(u => u.Status == parsedStatus);
        }

        if (!string.IsNullOrWhiteSpace(roleCode))
        {
            var normalizedRole = roleCode.Trim().ToLowerInvariant();
            query = query.Where(u =>
                db.UserRoles.Any(ur =>
                    ur.TenantId == tenantIdVo
                    && ur.UserId == u.Id
                    && db.Roles.Any(r => r.TenantId == tenantIdVo && r.Id == ur.RoleId && r.Code == normalizedRole)));
        }

        if (projectId.HasValue && projectId.Value != Guid.Empty)
        {
            var pid = projectId.Value;
            query = query.Where(u =>
                db.ProjectMembers.Any(pm => pm.TenantId == tenantIdVo && pm.UserId == u.Id && pm.ProjectId == pid));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            if (db.Database.IsRelational())
            {
                var pattern = $"%{term}%";
                query = query.Where(u =>
                    EF.Functions.ILike(u.Email, pattern)
                    || (u.FullNameAr != null && EF.Functions.ILike(u.FullNameAr, pattern))
                    || (u.FullNameEn != null && EF.Functions.ILike(u.FullNameEn, pattern)));
            }
            else
            {
                query = query.Where(u =>
                    u.Email.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (u.FullNameAr != null && u.FullNameAr.Contains(term, StringComparison.OrdinalIgnoreCase))
                    || (u.FullNameEn != null && u.FullNameEn.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }
        }

        var users = await query
            .OrderBy(u => u.CreatedAt)
            .ThenBy(u => u.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (users.Count == 0)
        {
            return Array.Empty<UserListItemDto>();
        }

        var userIds = users.Select(u => u.Id).ToArray();
        var roleRows = await (
            from ur in db.UserRoles.AsNoTracking()
            join r in db.Roles.AsNoTracking() on new { ur.TenantId, ur.RoleId } equals new { r.TenantId, RoleId = r.Id }
            where ur.TenantId == tenantIdVo && userIds.Contains(ur.UserId)
            select new { ur.UserId, r.Code }
        ).ToListAsync(cancellationToken).ConfigureAwait(false);

        var rolesByUser = roleRows
            .GroupBy(x => x.UserId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<string>)g.Select(x => x.Code).Distinct(StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToArray());

        return users
            .Select(u => new UserListItemDto(
                u.Id,
                u.TenantId.Value,
                u.Email,
                u.FullNameAr,
                u.FullNameEn,
                u.Phone,
                u.JobTitle,
                u.Status.ToString().ToLowerInvariant(),
                rolesByUser.TryGetValue(u.Id, out var r) ? r : Array.Empty<string>(),
                u.LastLoginAt,
                u.CreatedAt))
            .ToArray();
    }

    public async Task<Result<UserProfileResponse>> InviteUserAsync(
        Guid tenantId,
        Guid actorId,
        InviteUserRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Email))
        {
            return Result.Failure<UserProfileResponse>(Error.Validation(
                PlatformErrorCodes.ValidationFailed,
                "Email is required."));
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        if (!IsValidEmail(normalizedEmail))
        {
            return Result.Failure<UserProfileResponse>(Error.Validation(
                PlatformErrorCodes.ValidationFailed,
                "A valid email address is required."));
        }

        if (string.IsNullOrWhiteSpace(request.FullNameAr) && string.IsNullOrWhiteSpace(request.FullNameEn))
        {
            return Result.Failure<UserProfileResponse>(Error.Validation(
                PlatformErrorCodes.ValidationFailed,
                "At least one name (Arabic or English) is required."));
        }

        var requestedRoles = (request.RoleCodes ?? Array.Empty<string>())
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.Trim().ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(r => r, StringComparer.Ordinal)
            .ToArray();

        if (requestedRoles.Length == 0)
        {
            return Result.Failure<UserProfileResponse>(Error.Validation(
                PlatformErrorCodes.ValidationFailed,
                "At least one assignable role code is required."));
        }

        var normalizedLocale = string.Equals(request.Locale?.Trim(), "en", StringComparison.OrdinalIgnoreCase)
            ? "en"
            : "ar";

        var tenantIdVo = TenantId.From(tenantId);
        using var scope = tenantSetter.BeginScope(tenantIdVo);

        var tenant = await db.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (tenant is null || string.Equals(tenant.Status, "suspended", StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure<UserProfileResponse>(Error.Forbidden(
                "platform.tenant_suspended",
                "Tenant workspace is suspended."));
        }

        // Global email uniqueness across all tenants (Spec 01 §4.2: unique(email))
        var emailTaken = await db.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(u => u.Email == normalizedEmail, cancellationToken)
            .ConfigureAwait(false);

        if (emailTaken)
        {
            return Result.Failure<UserProfileResponse>(Error.Conflict(
                PlatformErrorCodes.UserEmailTaken,
                PlatformErrorCodes.English(PlatformErrorCodes.UserEmailTaken)));
        }

        // Validate invited role codes belong to this tenant, are internal, and are assignable
        var resolvedRoles = await db.Roles
            .AsNoTracking()
            .Where(r => r.TenantId == tenantIdVo && requestedRoles.Contains(r.Code))
            .ToDictionaryAsync(r => r.Code, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);

        foreach (var roleCode in requestedRoles)
        {
            if (!resolvedRoles.TryGetValue(roleCode, out var role))
            {
                return Result.Failure<UserProfileResponse>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    $"Role '{roleCode}' does not exist in this tenant."));
            }

            if (role.IsExternal)
            {
                return Result.Failure<UserProfileResponse>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    $"External role '{roleCode}' cannot be assigned to internal platform users."));
            }

            if (!role.IsAssignable)
            {
                return Result.Failure<UserProfileResponse>(Error.Validation(
                    PlatformErrorCodes.ValidationFailed,
                    $"Role '{roleCode}' is not assignable."));
            }
        }

        // Validate optional project scope & limits before opening write transaction
        var projectAssignments = new List<(Guid ProjectId, string[] RoleCodes, string LimitsJson, bool? CanSeeCosts, DateOnly? EndedOn)>();
        if (request.Projects is { Count: > 0 })
        {
            var seenProjects = new HashSet<Guid>();
            var allProjectRoleCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var proj in request.Projects)
            {
                if (proj is null || proj.ProjectId == Guid.Empty)
                {
                    return Result.Failure<UserProfileResponse>(Error.Validation(
                        PlatformErrorCodes.ValidationFailed,
                        "Each project assignment must specify a valid projectId."));
                }

                if (!seenProjects.Add(proj.ProjectId))
                {
                    return Result.Failure<UserProfileResponse>(Error.Validation(
                        PlatformErrorCodes.ValidationFailed,
                        $"Duplicate project assignment for project '{proj.ProjectId}'."));
                }

                string[] normalizedProjRoles;
                string normalizedLimitsJson;
                try
                {
                    normalizedProjRoles = ProjectMember.NormalizeRoleCodes(proj.RoleCodes);
                    normalizedLimitsJson = SerializeProjectLimits(proj.Limits);
                }
                catch (DomainRuleViolation ex)
                {
                    return Result.Failure<UserProfileResponse>(Error.Validation(ex.Code, ex.Message));
                }

                foreach (var rc in normalizedProjRoles)
                {
                    allProjectRoleCodes.Add(rc);
                }

                projectAssignments.Add((proj.ProjectId, normalizedProjRoles, normalizedLimitsJson, proj.CanSeeCosts, proj.EndedOn));
            }

            if (allProjectRoleCodes.Count > 0)
            {
                var knownCodes = await db.Roles
                    .AsNoTracking()
                    .Where(r => r.TenantId == tenantIdVo && allProjectRoleCodes.Contains(r.Code) && !r.IsExternal && r.IsAssignable)
                    .Select(r => r.Code)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

                var knownSet = new HashSet<string>(knownCodes, StringComparer.OrdinalIgnoreCase);
                foreach (var rc in allProjectRoleCodes)
                {
                    if (!knownSet.Contains(rc))
                    {
                        return Result.Failure<UserProfileResponse>(Error.Validation(
                            PlatformErrorCodes.ValidationFailed,
                            $"Project role '{rc}' does not exist or is not assignable in this tenant."));
                    }
                }
            }
        }

        var now = clock.UtcNow;
        var userId = Guid.CreateVersion7();
        var invitationId = Guid.CreateVersion7();
        var rawToken = UserInvitation.GenerateRawToken();
        var tokenHash = UserInvitation.HashToken(rawToken);
        var expiryDays = Math.Max(1, invitationOptions?.Value.ExpiryDays ?? 7);
        var expiresAt = now.AddDays(expiryDays);

        User user;
        try
        {
            user = User.Create(
                id: userId,
                tenantId: tenantIdVo,
                email: normalizedEmail,
                fullNameAr: request.FullNameAr,
                fullNameEn: request.FullNameEn,
                phone: request.Phone,
                jobTitle: request.JobTitle,
                locale: normalizedLocale);
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<UserProfileResponse>(Error.Validation(ex.Code, ex.Message));
        }

        var effectiveActorId = actorId == Guid.Empty ? (Guid?)null : actorId;

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
        try
        {
            db.Users.Add(user);

            foreach (var roleCode in requestedRoles)
            {
                db.UserRoles.Add(UserRole.Create(
                    Guid.NewGuid(),
                    tenantIdVo,
                    userId,
                    resolvedRoles[roleCode].Id,
                    validFrom: null,
                    validTo: null,
                    assignedAt: now,
                    assignedBy: effectiveActorId));
            }

            foreach (var proj in projectAssignments)
            {
                db.ProjectMembers.Add(ProjectMember.Create(
                    id: Ids.New(),
                    tenantId: tenantIdVo,
                    projectId: proj.ProjectId,
                    userId: userId,
                    roleCodes: proj.RoleCodes,
                    limitsJson: proj.LimitsJson,
                    canSeeCosts: proj.CanSeeCosts,
                    addedBy: actorId == Guid.Empty ? userId : actorId,
                    nowUtc: now,
                    endedOn: proj.EndedOn));
            }

            var invitation = UserInvitation.Create(
                invitationId,
                tenantIdVo,
                userId,
                tokenHash,
                now,
                expiresAt);

            db.UserInvitations.Add(invitation);

            var invitedEvent = new UserInvitedEvent(
                UserId: userId,
                Email: normalizedEmail,
                RoleCodes: requestedRoles,
                InvitedBy: actorId,
                InvitationId: invitationId,
                ExpiresAt: expiresAt);

            var envelope = new EventEnvelope<UserInvitedEvent>(
                EventId: Ids.New(),
                Type: UserInvitedEvent.EventTypeName,
                OccurredAt: now,
                TenantId: tenantId,
                ProjectId: null,
                ActorId: effectiveActorId,
                CorrelationId: Ids.New(),
                CausationId: null,
                Payload: invitedEvent);

            await outbox.PublishAsync(envelope, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            await auditLog.WriteAsync(
                db.Database.GetDbConnection(),
                transaction.GetDbTransaction(),
                new AuditEntry(
                    TenantId: tenantId,
                    UserId: effectiveActorId,
                    EntityType: "user",
                    EntityId: userId,
                    Action: "invite",
                    Before: null,
                    After: JsonSerializer.Serialize(new
                    {
                        email = normalizedEmail,
                        roles = requestedRoles,
                        project_ids = projectAssignments.Select(p => p.ProjectId).ToArray(),
                        invitation_id = invitationId,
                        expires_at = expiresAt
                    })),
                cancellationToken).ConfigureAwait(false);

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraint(ex, UniqueEmailConstraint) || IsUniqueState(ex))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<UserProfileResponse>(Error.Conflict(
                PlatformErrorCodes.UserEmailTaken,
                PlatformErrorCodes.English(PlatformErrorCodes.UserEmailTaken)));
        }
        catch (DbUpdateException ex) when (IsForeignKeyConstraint(ex, ProjectFkConstraint))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<UserProfileResponse>(Error.NotFound(
                PlatformErrorCodes.NotFound,
                "One or more specified projects were not found in this tenant."));
        }

        authContext.InvalidateTenantCache(tenantId);

        // Post-commit email delivery via IEmailSender; raw token stays strictly in memory.
        var sendResult = await SendInvitationEmailAsync(
            normalizedEmail,
            normalizedLocale,
            tenant.NameEn,
            tenant.NameAr,
            tenant.Code,
            rawToken,
            expiryDays,
            cancellationToken).ConfigureAwait(false);

        if (!sendResult.Accepted)
        {
            return Result.Failure<UserProfileResponse>(Error.Failure(
                PlatformErrorCodes.EmailDeliveryFailed,
                PlatformErrorCodes.English(PlatformErrorCodes.EmailDeliveryFailed)));
        }

        var trackedInv = await db.UserInvitations
            .FirstOrDefaultAsync(i => i.Id == invitationId, cancellationToken)
            .ConfigureAwait(false);
        if (trackedInv is not null)
        {
            trackedInv.MarkDelivered(clock.UtcNow, sendResult.ProviderMessageId);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return Result.Success(ToProfileResponse(user, requestedRoles));
    }

    public async Task<Result<UserProfileResponse>> ResendInvitationAsync(
        Guid tenantId,
        Guid actorId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = tenantSetter.BeginScope(tenantIdVo);

        var tenant = await db.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (tenant is null || string.Equals(tenant.Status, "suspended", StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure<UserProfileResponse>(Error.Forbidden(
                "platform.tenant_suspended",
                "Tenant workspace is suspended."));
        }

        var user = await db.Users
            .FirstOrDefaultAsync(u => u.TenantId == tenantIdVo && u.Id == userId, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
        {
            return Result.Failure<UserProfileResponse>(Error.NotFound(
                "platform.user_not_found",
                "User was not found."));
        }

        if (user.Status != UserStatus.Invited)
        {
            return Result.Failure<UserProfileResponse>(Error.Conflict(
                PlatformErrorCodes.ValidationFailed,
                "Only invited users can receive a resent invitation."));
        }

        var roleCodes = await (
            from ur in db.UserRoles.AsNoTracking()
            join r in db.Roles.AsNoTracking() on new { ur.TenantId, ur.RoleId } equals new { r.TenantId, RoleId = r.Id }
            where ur.TenantId == tenantIdVo && ur.UserId == userId
            orderby r.Code
            select r.Code
        ).ToArrayAsync(cancellationToken).ConfigureAwait(false);

        var now = clock.UtcNow;
        var expiryDays = Math.Max(1, invitationOptions?.Value.ExpiryDays ?? 7);
        var expiresAt = now.AddDays(expiryDays);
        var rawToken = UserInvitation.GenerateRawToken();
        var tokenHash = UserInvitation.HashToken(rawToken);
        var invitationId = Guid.CreateVersion7();
        var effectiveActorId = actorId == Guid.Empty ? (Guid?)null : actorId;

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);

        var existingInvitations = await db.UserInvitations
            .Where(i => i.TenantId == tenantIdVo && i.UserId == userId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var stale in existingInvitations)
        {
            stale.Revoke(now);
        }

        var nextSentCount = existingInvitations.Count == 0
            ? 1
            : existingInvitations.Max(i => i.SentCount) + 1;

        var invitation = UserInvitation.Create(
            invitationId,
            tenantIdVo,
            userId,
            tokenHash,
            now,
            expiresAt,
            nextSentCount);

        db.UserInvitations.Add(invitation);

        var invitedEvent = new UserInvitedEvent(
            UserId: userId,
            Email: user.Email,
            RoleCodes: roleCodes,
            InvitedBy: actorId,
            InvitationId: invitationId,
            ExpiresAt: expiresAt);

        var envelope = new EventEnvelope<UserInvitedEvent>(
            EventId: Ids.New(),
            Type: UserInvitedEvent.EventTypeName,
            OccurredAt: now,
            TenantId: tenantId,
            ProjectId: null,
            ActorId: effectiveActorId,
            CorrelationId: Ids.New(),
            CausationId: null,
            Payload: invitedEvent);

        await outbox.PublishAsync(envelope, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await auditLog.WriteAsync(
            db.Database.GetDbConnection(),
            transaction.GetDbTransaction(),
            new AuditEntry(
                TenantId: tenantId,
                UserId: effectiveActorId,
                EntityType: "user",
                EntityId: userId,
                Action: "resend_invitation",
                Before: null,
                After: JsonSerializer.Serialize(new
                {
                    invitation_id = invitationId,
                    sent_count = nextSentCount,
                    expires_at = expiresAt
                })),
            cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        var sendResult = await SendInvitationEmailAsync(
            user.Email,
            user.Locale,
            tenant.NameEn,
            tenant.NameAr,
            tenant.Code,
            rawToken,
            expiryDays,
            cancellationToken).ConfigureAwait(false);

        if (!sendResult.Accepted)
        {
            return Result.Failure<UserProfileResponse>(Error.Failure(
                PlatformErrorCodes.EmailDeliveryFailed,
                PlatformErrorCodes.English(PlatformErrorCodes.EmailDeliveryFailed)));
        }

        var trackedInv = await db.UserInvitations
            .FirstOrDefaultAsync(i => i.Id == invitationId, cancellationToken)
            .ConfigureAwait(false);
        if (trackedInv is not null)
        {
            trackedInv.MarkDelivered(clock.UtcNow, sendResult.ProviderMessageId);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return Result.Success(ToProfileResponse(user, roleCodes));
    }

    private async Task<EmailSendResult> SendInvitationEmailAsync(
        string recipientEmail,
        string locale,
        string? tenantNameEn,
        string? tenantNameAr,
        string tenantCode,
        string rawToken,
        int expiryDays,
        CancellationToken cancellationToken)
    {
        var invOpts = invitationOptions?.Value ?? new InvitationOptions();
        var acceptUrl = invOpts.BuildAcceptUrl(locale, rawToken);
        var companyName = !string.IsNullOrWhiteSpace(tenantNameEn)
            ? tenantNameEn
            : (!string.IsNullOrWhiteSpace(tenantNameAr) ? tenantNameAr : tenantCode);
        var subject = $"Invitation to join {companyName} on Bonyan";
        var htmlBody = $"<p>You have been invited to join <strong>{WebUtility.HtmlEncode(companyName)}</strong> on Bonyan.</p>" +
                       $"<p><a href=\"{WebUtility.HtmlEncode(acceptUrl)}\">Accept Invitation</a></p>" +
                       $"<p>This link expires in {expiryDays} days and can only be used once.</p>";
        var plainText = $"You have been invited to join {companyName} on Bonyan. Open this link to set your password: {acceptUrl}";

        return await emailSender
            .SendAsync(new EmailMessage(recipientEmail, subject, htmlBody, plainText), cancellationToken)
            .ConfigureAwait(false);
    }

    private static string SerializeProjectLimits(IReadOnlyDictionary<string, ProjectMemberLimitDto>? limits)
    {
        if (limits is null || limits.Count == 0)
        {
            return ProjectMember.EmptyLimitsJson;
        }

        var normalized = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (key, val) in limits)
        {
            if (string.IsNullOrWhiteSpace(key) || val is null)
            {
                throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Project limit entries must be non-empty.");
            }

            if (val.MaxAmount < 0)
            {
                throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Project limit maxAmount must be >= 0.");
            }

            if (string.IsNullOrWhiteSpace(val.Currency) || val.Currency.Trim().Length != 3)
            {
                throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Project limit currency must be a 3-letter ISO 4217 code.");
            }

            normalized[key.Trim().ToLowerInvariant()] = new
            {
                maxAmount = val.MaxAmount,
                currency = val.Currency.Trim().ToUpperInvariant()
            };
        }

        return ProjectMember.NormalizeLimitsJson(JsonSerializer.Serialize(normalized));
    }

    private static bool IsValidEmail(string email)
    {
        if (email.Length > 320 || !MailAddress.TryCreate(email, out var addr))
        {
            return false;
        }

        return string.Equals(addr.Address, email, StringComparison.OrdinalIgnoreCase);
    }

    private static UserProfileResponse ToProfileResponse(User user, IReadOnlyList<string> roles) =>
        new(
            user.Id,
            user.TenantId.Value,
            user.Email,
            user.FullNameAr,
            user.FullNameEn,
            user.Phone,
            user.JobTitle,
            user.Status.ToString().ToLowerInvariant(),
            user.Locale,
            user.Numerals,
            user.CalendarPref,
            user.TimeZone,
            user.MfaEnabled,
            user.LastLoginAt,
            Roles: roles);

    private static bool IsUniqueConstraint(DbUpdateException ex, string constraintName) =>
        ex.InnerException is PostgresException pg
        && pg.SqlState == PostgresErrorCodes.UniqueViolation
        && string.Equals(pg.ConstraintName, constraintName, StringComparison.OrdinalIgnoreCase);

    private static bool IsUniqueState(DbUpdateException ex) =>
        ex.InnerException is PostgresException pg
        && pg.SqlState == PostgresErrorCodes.UniqueViolation;

    private static bool IsForeignKeyConstraint(DbUpdateException ex, string constraintName) =>
        ex.InnerException is PostgresException pg
        && pg.SqlState == PostgresErrorCodes.ForeignKeyViolation
        && string.Equals(pg.ConstraintName, constraintName, StringComparison.OrdinalIgnoreCase);
}
