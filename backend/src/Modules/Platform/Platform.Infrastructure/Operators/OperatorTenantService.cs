using System.Text.Json;
using System.Text.RegularExpressions;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Entitlements;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Core.Application.Operators;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Approvals;
using Construction.Platform.Infrastructure.Entitlements;
using Construction.Platform.Infrastructure.Notifications;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Construction.Platform.Infrastructure.Operators;

public sealed partial class OperatorTenantService(
    PlatformDbContext db,
    ITenantRoleProvisioner roleProvisioner,
    IEntitlementManagementService entitlementManagement,
    IEntitlementService entitlementService,
    ITenantSetter tenantSetter,
    IAuditLog auditLog,
    IClock clock,
    IServiceScopeFactory? scopeFactory = null,
    IEmailSender? emailSender = null,
    IOutbox? outbox = null,
    IOptions<InvitationOptions>? invitationOptions = null,
    DefaultApprovalPolicySeeder? defaultPolicySeeder = null)
    : IOperatorTenantService
{
    public async Task<Result<CreateTenantResponse>> CreateTenantAsync(
        CreateTenantRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Code) || !TenantCodeRegex().IsMatch(request.Code.Trim().ToLowerInvariant()))
        {
            return Result.Failure<CreateTenantResponse>(
                Error.Validation(PlatformErrorCodes.ValidationFailed, "Tenant code must be 3-40 lowercase alphanumeric or hyphen characters."));
        }

        if (string.IsNullOrWhiteSpace(request.NameAr) && string.IsNullOrWhiteSpace(request.NameEn))
        {
            return Result.Failure<CreateTenantResponse>(
                Error.Validation(PlatformErrorCodes.TenantNameRequired, PlatformErrorCodes.English(PlatformErrorCodes.TenantNameRequired)));
        }

        if (string.IsNullOrWhiteSpace(request.AdminEmail))
        {
            return Result.Failure<CreateTenantResponse>(
                Error.Validation(PlatformErrorCodes.ValidationFailed, "AdminEmail is required."));
        }

        var normalizedCode = request.Code.Trim().ToLowerInvariant();
        var normalizedPlan = request.PlanCode?.Trim().ToLowerInvariant() ?? string.Empty;
        var normalizedEmail = request.AdminEmail.Trim().ToLowerInvariant();

        var plan = await db.Plans
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Code == normalizedPlan, cancellationToken)
            .ConfigureAwait(false);

        if (plan is null)
        {
            return Result.Failure<CreateTenantResponse>(
                Error.NotFound(PlatformErrorCodes.PlanNotFound, PlatformErrorCodes.English(PlatformErrorCodes.PlanNotFound)));
        }

        if (!plan.IsAvailableForNewSubscriptions)
        {
            return Result.Failure<CreateTenantResponse>(
                Error.Validation(PlatformErrorCodes.PlanUnavailable, PlatformErrorCodes.English(PlatformErrorCodes.PlanUnavailable)));
        }

        var codeExists = await db.Tenants
            .AsNoTracking()
            .AnyAsync(t => t.Code == normalizedCode, cancellationToken)
            .ConfigureAwait(false);

        if (codeExists)
        {
            return Result.Failure<CreateTenantResponse>(
                Error.Conflict(PlatformErrorCodes.TenantCodeTaken, PlatformErrorCodes.English(PlatformErrorCodes.TenantCodeTaken)));
        }

        var emailTaken = await db.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(u => u.Email == normalizedEmail, cancellationToken)
            .ConfigureAwait(false);

        if (emailTaken)
        {
            return Result.Failure<CreateTenantResponse>(
                Error.Conflict(PlatformErrorCodes.UserEmailTaken, PlatformErrorCodes.English(PlatformErrorCodes.UserEmailTaken)));
        }

        // Step 1: Persist Tenant in "provisioning" status (non-atomic multi-step workflow).
        var tenantId = Guid.CreateVersion7();
        var tenant = Tenant.Create(
            tenantId,
            normalizedCode,
            request.NameAr,
            request.NameEn,
            normalizedPlan,
            request.BaseCurrency,
            request.TimeZone,
            request.DefaultLocale,
            request.CountryCode);

        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return await CompleteProvisioningStepsAsync(
            tenant,
            normalizedEmail,
            request.AdminFullNameAr,
            request.AdminFullNameEn,
            operatorId,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<CreateTenantResponse>> RetryProvisioningAsync(
        Guid tenantId,
        Guid operatorId,
        RetryProvisioningRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var tenant = await db.Tenants
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (tenant is null)
        {
            return Result.Failure<CreateTenantResponse>(
                Error.NotFound(PlatformErrorCodes.NotFound, "Tenant was not found."));
        }

        if (!string.Equals(tenant.Status, "provisioning", StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure<CreateTenantResponse>(
                Error.Conflict(PlatformErrorCodes.TenantProvisioningInvalidState, PlatformErrorCodes.English(PlatformErrorCodes.TenantProvisioningInvalidState)));
        }

        var tenantIdVo = TenantId.From(tenant.Id);
        string adminEmail;
        using (tenantSetter.BeginScope(tenantIdVo))
        {
            var existingAdminEmail = await db.Users
                .AsNoTracking()
                .Where(u => u.TenantId == tenantIdVo)
                .OrderBy(u => u.CreatedAt)
                .Select(u => u.Email)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            if (!string.IsNullOrWhiteSpace(existingAdminEmail))
            {
                adminEmail = existingAdminEmail;
            }
            else if (!string.IsNullOrWhiteSpace(request?.AdminEmail))
            {
                adminEmail = request.AdminEmail.Trim().ToLowerInvariant();
                var emailTaken = await db.Users
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .AnyAsync(u => u.Email == adminEmail, cancellationToken)
                    .ConfigureAwait(false);

                if (emailTaken)
                {
                    return Result.Failure<CreateTenantResponse>(
                        Error.Conflict(PlatformErrorCodes.UserEmailTaken, PlatformErrorCodes.English(PlatformErrorCodes.UserEmailTaken)));
                }
            }
            else
            {
                return Result.Failure<CreateTenantResponse>(
                    Error.Validation(
                        PlatformErrorCodes.ValidationFailed,
                        "AdminEmail is required to resume provisioning because no initial admin user exists yet."));
            }
        }

        return await CompleteProvisioningStepsAsync(
            tenant,
            adminEmail,
            request?.AdminFullNameAr,
            request?.AdminFullNameEn,
            operatorId,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TenantSummaryDto>> ListTenantsAsync(CancellationToken cancellationToken = default) =>
        await db.Tenants
            .AsNoTracking()
            .OrderBy(t => t.Code)
            .Select(t => new TenantSummaryDto(
                t.Id,
                t.Code,
                t.NameAr,
                t.NameEn,
                t.Status,
                t.PlanCode,
                t.EntitlementsVersion))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<Result<TenantDetailDto>> GetTenantAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var tenant = await db.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (tenant is null)
        {
            return Result.Failure<TenantDetailDto>(
                Error.NotFound(PlatformErrorCodes.NotFound, "Tenant was not found."));
        }

        var snapshot = await entitlementService.GetSnapshotAsync(tenant.Id, cancellationToken).ConfigureAwait(false);

        return Result.Success(new TenantDetailDto(
            tenant.Id,
            tenant.Code,
            tenant.NameAr,
            tenant.NameEn,
            tenant.Status,
            tenant.PlanCode,
            tenant.BaseCurrency,
            tenant.TimeZone,
            tenant.DefaultLocale,
            tenant.CountryCode,
            tenant.PermissionsVersion,
            tenant.EntitlementsVersion,
            snapshot.Modules));
    }

    private async Task<Result<CreateTenantResponse>> CompleteProvisioningStepsAsync(
        Tenant tenant,
        string adminEmail,
        string? adminFullNameAr,
        string? adminFullNameEn,
        Guid operatorId,
        CancellationToken cancellationToken)
    {
        var tenantIdVo = TenantId.From(tenant.Id);

        // Step 2: Provision 16 system roles in TenantRoleProvisioner's own transaction (idempotent).
        if (scopeFactory is not null)
        {
            await using var roleScope = scopeFactory.CreateAsyncScope();
            var scopedProvisioner = roleScope.ServiceProvider.GetRequiredService<ITenantRoleProvisioner>();
            await scopedProvisioner.ProvisionTenantAsync(tenant.Id, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await roleProvisioner.ProvisionTenantAsync(tenant.Id, cancellationToken).ConfigureAwait(false);
        }

        // PLT-216b: seed baseline approval policies idempotently after system roles exist.
        if (defaultPolicySeeder is not null)
        {
            await defaultPolicySeeder.EnsureDefaultsAsync(tenant.Id, tenant.BaseCurrency, cancellationToken)
                .ConfigureAwait(false);
        }
        else if (scopeFactory is not null)
        {
            await using var seedScope = scopeFactory.CreateAsyncScope();
            var seeder = seedScope.ServiceProvider.GetService<DefaultApprovalPolicySeeder>();
            if (seeder is not null)
            {
                await seeder.EnsureDefaultsAsync(tenant.Id, tenant.BaseCurrency, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        // Step 3: Idempotently create initial invited tenant_admin user, role assignment, and invitation.
        Guid adminUserId;
        UserStatus adminUserStatus;
        UserInvitation? pendingInvitationToDeliver = null;
        string? rawInvitationToken = null;

        using (tenantSetter.BeginScope(tenantIdVo))
        {
            var existingUser = await db.Users
                .FirstOrDefaultAsync(u => u.TenantId == tenantIdVo && u.Email == adminEmail, cancellationToken)
                .ConfigureAwait(false);

            if (existingUser is null)
            {
                adminUserId = Guid.CreateVersion7();
                var fullNameEn = string.IsNullOrWhiteSpace(adminFullNameEn) && string.IsNullOrWhiteSpace(adminFullNameAr)
                    ? "Tenant Administrator"
                    : adminFullNameEn;
                var adminUser = User.Create(
                    adminUserId,
                    tenantIdVo,
                    adminEmail,
                    adminFullNameAr,
                    fullNameEn,
                    locale: tenant.DefaultLocale);

                db.Users.Add(adminUser);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                adminUserStatus = adminUser.Status;
            }
            else
            {
                adminUserId = existingUser.Id;
                adminUserStatus = existingUser.Status;
            }

            var adminRole = await db.Roles
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.TenantId == tenantIdVo && r.Code == "tenant_admin", cancellationToken)
                .ConfigureAwait(false);

            if (adminRole is not null)
            {
                var hasRole = await db.UserRoles
                    .AnyAsync(ur => ur.TenantId == tenantIdVo && ur.UserId == adminUserId && ur.RoleId == adminRole.Id, cancellationToken)
                    .ConfigureAwait(false);

                if (!hasRole)
                {
                    db.UserRoles.Add(UserRole.Create(
                        Guid.CreateVersion7(),
                        tenantIdVo,
                        adminUserId,
                        adminRole.Id,
                        validFrom: null,
                        validTo: null,
                        assignedAt: clock.UtcNow,
                        assignedBy: null));
                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
            }

            // Step 3a: Create or preserve tenant_admin invitation + publish platform.user.invited.v1 atomically.
            if (adminUserStatus == UserStatus.Invited)
            {
                var now = clock.UtcNow;
                var existingInvitations = await db.UserInvitations
                    .Where(i => i.TenantId == tenantIdVo && i.UserId == adminUserId)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

                var validDelivered = existingInvitations.FirstOrDefault(i => i.IsDeliveredAndValid(now));
                if (validDelivered is null)
                {
                    await using var invTx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
                    foreach (var stale in existingInvitations)
                    {
                        stale.Revoke(now);
                    }

                    var nextSentCount = existingInvitations.Count == 0
                        ? 1
                        : existingInvitations.Max(i => i.SentCount) + 1;

                    var expiryDays = Math.Max(1, invitationOptions?.Value.ExpiryDays ?? 7);
                    rawInvitationToken = UserInvitation.GenerateRawToken();
                    var tokenHash = UserInvitation.HashToken(rawInvitationToken);
                    var invitationId = Guid.CreateVersion7();
                    var expiresAt = now.AddDays(expiryDays);

                    pendingInvitationToDeliver = UserInvitation.Create(
                        invitationId,
                        tenantIdVo,
                        adminUserId,
                        tokenHash,
                        now,
                        expiresAt,
                        nextSentCount);

                    db.UserInvitations.Add(pendingInvitationToDeliver);

                    if (outbox is not null)
                    {
                        var invitedEvent = new UserInvitedEvent(
                            UserId: adminUserId,
                            Email: adminEmail,
                            RoleCodes: ["tenant_admin"],
                            InvitedBy: operatorId,
                            InvitationId: invitationId,
                            ExpiresAt: expiresAt);

                        var envelope = new EventEnvelope<UserInvitedEvent>(
                            EventId: Ids.New(),
                            Type: UserInvitedEvent.EventTypeName,
                            OccurredAt: now,
                            TenantId: tenant.Id,
                            ProjectId: null,
                            ActorId: operatorId,
                            CorrelationId: Ids.New(),
                            CausationId: null,
                            Payload: invitedEvent);

                        await outbox.PublishAsync(envelope, cancellationToken).ConfigureAwait(false);
                    }

                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    await invTx.CommitAsync(cancellationToken).ConfigureAwait(false);
                }
            }
        }

        // Step 3b: Send invitation email via IEmailSender (post-commit, before tenant activation).
        // Raw token stays strictly in memory and is never persisted or logged.
        if (pendingInvitationToDeliver is not null && rawInvitationToken is not null && emailSender is not null)
        {
            var invOpts = invitationOptions?.Value ?? new InvitationOptions();
            var acceptUrl = invOpts.BuildAcceptUrl(tenant.DefaultLocale, rawInvitationToken);
            var companyName = !string.IsNullOrWhiteSpace(tenant.NameEn) ? tenant.NameEn : (tenant.NameAr ?? tenant.Code);
            var subject = $"Invitation to join {companyName} on Bonyan";
            var htmlBody = $"<p>You have been invited as Tenant Administrator for <strong>{System.Net.WebUtility.HtmlEncode(companyName)}</strong>.</p>" +
                           $"<p><a href=\"{System.Net.WebUtility.HtmlEncode(acceptUrl)}\">Accept Invitation</a></p>" +
                           $"<p>This link expires in {Math.Max(1, invOpts.ExpiryDays)} days and can only be used once.</p>";
            var plainText = $"You have been invited as Tenant Administrator for {companyName}. Open this link to set your password: {acceptUrl}";

            var sendResult = await emailSender
                .SendAsync(new EmailMessage(adminEmail, subject, htmlBody, plainText), cancellationToken)
                .ConfigureAwait(false);

            if (!sendResult.Accepted)
            {
                return Result.Failure<CreateTenantResponse>(
                    Error.Failure(
                        PlatformErrorCodes.EmailDeliveryFailed,
                        PlatformErrorCodes.English(PlatformErrorCodes.EmailDeliveryFailed)));
            }

            using (tenantSetter.BeginScope(tenantIdVo))
            {
                var trackedInv = await db.UserInvitations
                    .FirstOrDefaultAsync(i => i.Id == pendingInvitationToDeliver.Id, cancellationToken)
                    .ConfigureAwait(false);
                if (trackedInv is not null)
                {
                    trackedInv.MarkDelivered(clock.UtcNow, sendResult.ProviderMessageId);
                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
            }
        }

        // Step 4: Materialize Plan-included modules via IEntitlementManagementService (each in its own tx, idempotent).
        var today = OperatorCatalogService.TodayForTimeZone(clock, tenant.TimeZone);
        var planModules = await db.PlanModuleDefaults
            .AsNoTracking()
            .Where(d => d.PlanCode == tenant.PlanCode && d.Included)
            .Join(
                db.ModuleCatalog.AsNoTracking(),
                d => d.ModuleCode,
                m => m.Code,
                (d, m) => new { Default = d, Module = m })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Enable dependency modules before dependents via topological sort.
        var catalog = await db.ModuleCatalog.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var ordered = OperatorCatalogService.OrderByDependencies(
            planModules.Select(x => x.Default),
            d => d.ModuleCode,
            catalog);

        foreach (var item in ordered)
        {
            var cmd = new GrantOrUpdateEntitlementCommand(
                TenantId: tenant.Id,
                ModuleCode: item.ModuleCode,
                Source: EntitlementSource.Plan,
                PlanCode: tenant.PlanCode,
                Status: EntitlementStatus.Active,
                StartsOn: today,
                EndsOn: null,
                LimitsOverrideJson: PlanModuleDefault.EmptyLimitsJson,
                Reason: "Initial tenant provisioning",
                ChangedByOperatorId: operatorId);

            Result<EntitlementMutationResult> grantResult;
            if (scopeFactory is not null)
            {
                await using var entScope = scopeFactory.CreateAsyncScope();
                var scopedEnt = entScope.ServiceProvider.GetRequiredService<IEntitlementManagementService>();
                grantResult = await scopedEnt.GrantOrUpdateAsync(cmd, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                grantResult = await entitlementManagement.GrantOrUpdateAsync(cmd, cancellationToken).ConfigureAwait(false);
            }

            if (grantResult.IsFailure)
            {
                return Result.Failure<CreateTenantResponse>(grantResult.Error);
            }
        }

        // Step 5: Transition Tenant.Status from "provisioning" -> "active" and write operator audit row.
        if (scopeFactory is not null)
        {
            await using var actScope = scopeFactory.CreateAsyncScope();
            var scopedDb = actScope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var scopedSetter = actScope.ServiceProvider.GetRequiredService<ITenantSetter>();
            var scopedAudit = actScope.ServiceProvider.GetRequiredService<IAuditLog>();
            using var _ = scopedSetter.BeginScope(tenantIdVo);
            await using var tx = await scopedDb.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            var trackedTenant = await scopedDb.Tenants
                .FirstAsync(t => t.Id == tenant.Id, cancellationToken)
                .ConfigureAwait(false);

            trackedTenant.Activate("active");
            await scopedDb.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            await scopedAudit.WriteAsync(scopedDb.Database.GetDbConnection(), tx.GetDbTransaction(), new AuditEntry(
                TenantId: trackedTenant.Id,
                UserId: operatorId,
                EntityType: "tenant",
                EntityId: trackedTenant.Id,
                Action: "tenant.provisioned",
                Before: null,
                After: JsonSerializer.Serialize(new
                {
                    trackedTenant.Code,
                    trackedTenant.Status,
                    trackedTenant.PlanCode,
                    AdminUserId = adminUserId,
                    AdminEmail = adminEmail
                }),
                Reason: "Operator tenant provisioning",
                ActorType: "operator"), cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

            return Result.Success(new CreateTenantResponse(
                trackedTenant.Id,
                trackedTenant.Code,
                trackedTenant.Status,
                trackedTenant.PlanCode,
                adminUserId,
                adminEmail,
                trackedTenant.EntitlementsVersion));
        }

        using (tenantSetter.BeginScope(tenantIdVo))
        {
            await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            var trackedTenant = await db.Tenants
                .FirstAsync(t => t.Id == tenant.Id, cancellationToken)
                .ConfigureAwait(false);

            trackedTenant.Activate("active");
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            var conn = db.Database.GetDbConnection();
            var dbTx = tx.GetDbTransaction();
            await auditLog.WriteAsync(conn, dbTx, new AuditEntry(
                TenantId: trackedTenant.Id,
                UserId: operatorId,
                EntityType: "tenant",
                EntityId: trackedTenant.Id,
                Action: "tenant.provisioned",
                Before: null,
                After: JsonSerializer.Serialize(new
                {
                    trackedTenant.Code,
                    trackedTenant.Status,
                    trackedTenant.PlanCode,
                    AdminUserId = adminUserId,
                    AdminEmail = adminEmail
                }),
                Reason: "Operator tenant provisioning",
                ActorType: "operator"), cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

            return Result.Success(new CreateTenantResponse(
                trackedTenant.Id,
                trackedTenant.Code,
                trackedTenant.Status,
                trackedTenant.PlanCode,
                adminUserId,
                adminEmail,
                trackedTenant.EntitlementsVersion));
        }
    }

    [GeneratedRegex("^[a-z0-9-]{3,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex TenantCodeRegex();
}
