using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Entitlements;
using Construction.Platform.Core.Application.Operators;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Infrastructure.Entitlements;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform.Infrastructure.Operators;

public sealed class OperatorPlanAndEntitlementService(
    PlatformDbContext db,
    IEntitlementManagementService entitlementManagement,
    IUsageMeterReader usageMeterReader,
    ITenantSetter tenantSetter,
    IOutbox outbox,
    IAuditLog auditLog,
    IClock clock,
    IServiceScopeFactory? scopeFactory = null)
    : IOperatorPlanAndEntitlementService
{
    private static readonly TimeSpan DowngradeReviewTtl = TimeSpan.FromHours(24);

    public async Task<Result<EntitlementMutationResult>> GrantEntitlementAsync(
        Guid tenantId,
        GrantTenantEntitlementRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default)
    {
        var tenant = await db.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (tenant is null)
        {
            return Result.Failure<EntitlementMutationResult>(
                Error.NotFound(PlatformErrorCodes.NotFound, "Tenant was not found."));
        }

        var today = OperatorCatalogService.TodayForTimeZone(clock, tenant.TimeZone);
        var cmd = new GrantOrUpdateEntitlementCommand(
            TenantId: tenantId,
            ModuleCode: request.ModuleCode,
            Source: request.Source,
            PlanCode: request.PlanCode ?? tenant.PlanCode,
            Status: request.Status,
            StartsOn: request.StartsOn ?? today,
            EndsOn: request.EndsOn,
            LimitsOverrideJson: request.LimitsOverride is null ? null : OperatorCatalogService.SerializeLimits(request.LimitsOverride),
            FeaturesAdd: request.FeaturesAdd,
            FeaturesRemove: request.FeaturesRemove,
            ContractRef: request.ContractRef,
            Reason: request.Reason,
            ChangedByOperatorId: operatorId);

        Result<EntitlementMutationResult> result;
        if (scopeFactory is not null)
        {
            await using var entScope = scopeFactory.CreateAsyncScope();
            var scopedEnt = entScope.ServiceProvider.GetRequiredService<IEntitlementManagementService>();
            result = await scopedEnt.GrantOrUpdateAsync(cmd, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            result = await entitlementManagement.GrantOrUpdateAsync(cmd, cancellationToken).ConfigureAwait(false);
        }
        if (result.IsFailure)
        {
            return result;
        }

        await WriteTenantOperatorAuditAsync(
            tenantId,
            operatorId,
            "entitlement",
            result.Value.EntitlementId,
            "entitlement.granted",
            null,
            new
            {
                result.Value.ModuleCode,
                result.Value.PreviousStatus,
                result.Value.NewStatus,
                request.Source
            },
            request.Reason ?? "Operator entitlement grant",
            cancellationToken).ConfigureAwait(false);

        return result;
    }

    public async Task<Result<EntitlementMutationResult>> ChangeModuleSubPlanAsync(
        Guid tenantId,
        string moduleCode,
        ChangeModuleSubPlanRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default)
    {
        var tenant = await db.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (tenant is null)
        {
            return Result.Failure<EntitlementMutationResult>(
                Error.NotFound(PlatformErrorCodes.NotFound, "Tenant was not found."));
        }

        var tenantIdVo = TenantId.From(tenantId);
        TenantModuleEntitlement? existing;
        using (tenantSetter.BeginScope(tenantIdVo))
        {
            var normalizedModule = moduleCode.Trim().ToLowerInvariant();
            existing = await db.TenantModuleEntitlements
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.TenantId == tenantIdVo && e.ModuleCode == normalizedModule, cancellationToken)
                .ConfigureAwait(false);
        }

        var today = OperatorCatalogService.TodayForTimeZone(clock, tenant.TimeZone);
        var cmd = new GrantOrUpdateEntitlementCommand(
            TenantId: tenantId,
            ModuleCode: moduleCode,
            Source: existing?.Source ?? EntitlementSource.Manual,
            PlanCode: request.PlanCode ?? existing?.PlanCode ?? tenant.PlanCode,
            Status: request.Status ?? existing?.Status ?? EntitlementStatus.Active,
            StartsOn: existing?.StartsOn ?? today,
            EndsOn: request.EndsOn ?? existing?.EndsOn,
            LimitsOverrideJson: request.LimitsOverride is null ? existing?.LimitsOverrideJson : OperatorCatalogService.SerializeLimits(request.LimitsOverride),
            FeaturesAdd: request.FeaturesAdd,
            FeaturesRemove: request.FeaturesRemove,
            ContractRef: existing?.ContractRef,
            Reason: request.Reason,
            ChangedByOperatorId: operatorId);

        Result<EntitlementMutationResult> result;
        if (scopeFactory is not null)
        {
            await using var entScope = scopeFactory.CreateAsyncScope();
            var scopedEnt = entScope.ServiceProvider.GetRequiredService<IEntitlementManagementService>();
            result = await scopedEnt.GrantOrUpdateAsync(cmd, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            result = await entitlementManagement.GrantOrUpdateAsync(cmd, cancellationToken).ConfigureAwait(false);
        }
        if (result.IsFailure)
        {
            return result;
        }

        await WriteTenantOperatorAuditAsync(
            tenantId,
            operatorId,
            "entitlement",
            result.Value.EntitlementId,
            "entitlement.subplan_changed",
            null,
            new { result.Value.ModuleCode, PlanCode = cmd.PlanCode, result.Value.NewStatus },
            request.Reason ?? "Operator module sub-plan change",
            cancellationToken).ConfigureAwait(false);

        return result;
    }

    public async Task<Result<ChangeTenantPlanResponse>> ChangeTenantPlanAsync(
        Guid tenantId,
        ChangeTenantPlanRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Result.Failure<ChangeTenantPlanResponse>(
                Error.Validation(PlatformErrorCodes.SensitiveReasonRequired, PlatformErrorCodes.English(PlatformErrorCodes.SensitiveReasonRequired)));
        }

        var tenant = await db.Tenants
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (tenant is null)
        {
            return Result.Failure<ChangeTenantPlanResponse>(
                Error.NotFound(PlatformErrorCodes.NotFound, "Tenant was not found."));
        }

        var normalizedTarget = request.TargetPlanCode?.Trim().ToLowerInvariant() ?? string.Empty;
        var targetPlan = await db.Plans
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Code == normalizedTarget, cancellationToken)
            .ConfigureAwait(false);

        if (targetPlan is null)
        {
            return Result.Failure<ChangeTenantPlanResponse>(
                Error.NotFound(PlatformErrorCodes.PlanNotFound, PlatformErrorCodes.English(PlatformErrorCodes.PlanNotFound)));
        }

        var currentPlan = await db.Plans
            .AsNoTracking()
            .FirstAsync(p => p.Code == tenant.PlanCode, cancellationToken)
            .ConfigureAwait(false);

        // Phase 1 Downgrade Path: NEVER mutates tenant.PlanCode or entitlements.
        if (targetPlan.TierRank < currentPlan.TierRank)
        {
            var targetLimits = await CollectPlanLimitsAsync(targetPlan.Code, cancellationToken).ConfigureAwait(false);
            var verification = await usageMeterReader
                .VerifyPlanLimitsAsync(tenantId, targetLimits, cancellationToken)
                .ConfigureAwait(false);

            var now = clock.UtcNow;
            var reviewId = Guid.CreateVersion7();

            if (verification.Status == UsageVerificationStatus.Unavailable)
            {
                var review = PlanDowngradeReview.Create(
                    reviewId,
                    tenantId,
                    currentPlan.Code,
                    targetPlan.Code,
                    DowngradeReviewStatus.UsageVerificationUnavailable,
                    request.Reason,
                    operatorId,
                    now,
                    now.Add(DowngradeReviewTtl));

                db.PlanDowngradeReviews.Add(review);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                await WriteTenantOperatorAuditAsync(
                    tenantId,
                    operatorId,
                    "tenant",
                    tenantId,
                    "tenant.plan_downgrade_reviewed",
                    new { tenant.PlanCode },
                    new { TargetPlanCode = targetPlan.Code, ReviewId = reviewId, Status = "UsageVerificationUnavailable" },
                    request.Reason,
                    cancellationToken).ConfigureAwait(false);

                return Result.Success(new ChangeTenantPlanResponse(
                    tenantId,
                    currentPlan.Code,
                    targetPlan.Code,
                    Applied: false,
                    Status: PlanChangeOutcomeStatus.UsageVerificationUnavailable,
                    ReviewId: reviewId));
            }

            if (verification.Status == UsageVerificationStatus.ExceedsUsage)
            {
                var review = PlanDowngradeReview.Create(
                    reviewId,
                    tenantId,
                    currentPlan.Code,
                    targetPlan.Code,
                    DowngradeReviewStatus.ExceedsUsage,
                    request.Reason,
                    operatorId,
                    now,
                    now.Add(DowngradeReviewTtl));

                db.PlanDowngradeReviews.Add(review);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                await WriteTenantOperatorAuditAsync(
                    tenantId,
                    operatorId,
                    "tenant",
                    tenantId,
                    "tenant.plan_downgrade_blocked_usage",
                    new { tenant.PlanCode },
                    new { TargetPlanCode = targetPlan.Code, ReviewId = reviewId, Violations = verification.Violations },
                    request.Reason,
                    cancellationToken).ConfigureAwait(false);

                return Result.Failure<ChangeTenantPlanResponse>(
                    Error.Validation(
                        PlatformErrorCodes.DowngradeExceedsUsage,
                        PlatformErrorCodes.English(PlatformErrorCodes.DowngradeExceedsUsage)));
            }

            // Usage verified compatible -> persist PendingConfirmation review without mutating Plan.
            var pendingReview = PlanDowngradeReview.Create(
                reviewId,
                tenantId,
                currentPlan.Code,
                targetPlan.Code,
                DowngradeReviewStatus.PendingConfirmation,
                request.Reason,
                operatorId,
                now,
                now.Add(DowngradeReviewTtl));

            db.PlanDowngradeReviews.Add(pendingReview);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            await WriteTenantOperatorAuditAsync(
                tenantId,
                operatorId,
                "tenant",
                tenantId,
                "tenant.plan_downgrade_pending_confirmation",
                new { tenant.PlanCode },
                new { TargetPlanCode = targetPlan.Code, ReviewId = reviewId, pendingReview.ExpiresAt },
                request.Reason,
                cancellationToken).ConfigureAwait(false);

            return Result.Success(new ChangeTenantPlanResponse(
                tenantId,
                currentPlan.Code,
                targetPlan.Code,
                Applied: false,
                Status: PlanChangeOutcomeStatus.PendingConfirmation,
                ReviewId: reviewId,
                ExpiresAt: pendingReview.ExpiresAt));
        }

        // Upgrade / Lateral Plan Change: Apply immediately, materialize newly included modules, preserve Manual grants & existing modules.
        return await ApplyPlanChangeAsync(
            tenant,
            currentPlan.Code,
            targetPlan.Code,
            request.Reason,
            operatorId,
            reviewToMarkApplied: null,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<ChangeTenantPlanResponse>> ConfirmPlanDowngradeAsync(
        Guid tenantId,
        ConfirmPlanDowngradeRequest request,
        Guid operatorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Result.Failure<ChangeTenantPlanResponse>(
                Error.Validation(PlatformErrorCodes.SensitiveReasonRequired, PlatformErrorCodes.English(PlatformErrorCodes.SensitiveReasonRequired)));
        }

        var review = await db.PlanDowngradeReviews
            .FirstOrDefaultAsync(r => r.Id == request.ReviewId && r.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (review is null)
        {
            return Result.Failure<ChangeTenantPlanResponse>(
                Error.NotFound(PlatformErrorCodes.DowngradeReviewNotFound, PlatformErrorCodes.English(PlatformErrorCodes.DowngradeReviewNotFound)));
        }

        var now = clock.UtcNow;
        if (review.Status != DowngradeReviewStatus.PendingConfirmation || review.ExpiresAt <= now)
        {
            if (review.Status == DowngradeReviewStatus.PendingConfirmation && review.ExpiresAt <= now)
            {
                review.MarkExpired();
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            return Result.Failure<ChangeTenantPlanResponse>(
                Error.Conflict(PlatformErrorCodes.DowngradeReviewInvalidState, PlatformErrorCodes.English(PlatformErrorCodes.DowngradeReviewInvalidState)));
        }

        var tenant = await db.Tenants
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (tenant is null)
        {
            return Result.Failure<ChangeTenantPlanResponse>(
                Error.NotFound(PlatformErrorCodes.NotFound, "Tenant was not found."));
        }

        if (!string.Equals(tenant.PlanCode, review.CurrentPlanCode, StringComparison.OrdinalIgnoreCase))
        {
            review.MarkExpired();
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return Result.Failure<ChangeTenantPlanResponse>(
                Error.Conflict(
                    PlatformErrorCodes.DowngradeReviewInvalidState,
                    "The tenant's plan has changed since this downgrade review was created."));
        }

        // Phase 2 ALWAYS re-verifies usage compatibility; never bypasses BR-CTL-09.
        var targetLimits = await CollectPlanLimitsAsync(review.TargetPlanCode, cancellationToken).ConfigureAwait(false);
        var verification = await usageMeterReader
            .VerifyPlanLimitsAsync(tenantId, targetLimits, cancellationToken)
            .ConfigureAwait(false);

        if (verification.Status == UsageVerificationStatus.Unavailable)
        {
            return Result.Failure<ChangeTenantPlanResponse>(
                Error.Validation(
                    PlatformErrorCodes.UsageVerificationUnavailable,
                    PlatformErrorCodes.English(PlatformErrorCodes.UsageVerificationUnavailable)));
        }

        if (verification.Status == UsageVerificationStatus.ExceedsUsage)
        {
            return Result.Failure<ChangeTenantPlanResponse>(
                Error.Validation(
                    PlatformErrorCodes.DowngradeExceedsUsage,
                    PlatformErrorCodes.English(PlatformErrorCodes.DowngradeExceedsUsage)));
        }

        return await ApplyPlanChangeAsync(
            tenant,
            tenant.PlanCode,
            review.TargetPlanCode,
            request.Reason,
            operatorId,
            review,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<ChangeTenantPlanResponse>> ApplyPlanChangeAsync(
        Construction.Platform.Core.Domain.Tenancy.Tenant tenant,
        string previousPlanCode,
        string targetPlanCode,
        string reason,
        Guid operatorId,
        PlanDowngradeReview? reviewToMarkApplied,
        CancellationToken cancellationToken)
    {
        var tenantIdVo = TenantId.From(tenant.Id);
        var today = OperatorCatalogService.TodayForTimeZone(clock, tenant.TimeZone);
        var now = clock.UtcNow;

        // Materialize newly included Plan modules without revoking existing modules and without overwriting Manual grants.
        var targetModules = await db.PlanModuleDefaults
            .AsNoTracking()
            .Where(d => d.PlanCode == targetPlanCode && d.Included)
            .Join(
                db.ModuleCatalog.AsNoTracking(),
                d => d.ModuleCode,
                m => m.Code,
                (d, m) => new { Default = d, Module = m })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        List<TenantModuleEntitlement> existingEntitlements;
        using (tenantSetter.BeginScope(tenantIdVo))
        {
            existingEntitlements = await db.TenantModuleEntitlements
                .AsNoTracking()
                .Where(e => e.TenantId == tenantIdVo)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        var catalog = await db.ModuleCatalog.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var ordered = OperatorCatalogService.OrderByDependencies(
            targetModules.Select(x => x.Default),
            d => d.ModuleCode,
            catalog);

        foreach (var item in ordered)
        {
            var existing = existingEntitlements.FirstOrDefault(
                e => string.Equals(e.ModuleCode, item.ModuleCode, StringComparison.OrdinalIgnoreCase));

            if (existing is { Source: EntitlementSource.Manual })
            {
                continue;
            }

            var cmd = new GrantOrUpdateEntitlementCommand(
                TenantId: tenant.Id,
                ModuleCode: item.ModuleCode,
                Source: EntitlementSource.Plan,
                PlanCode: targetPlanCode,
                Status: EntitlementStatus.Active,
                StartsOn: existing?.StartsOn ?? today,
                EndsOn: null,
                LimitsOverrideJson: item.LimitsJson,
                Reason: reason,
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
                return Result.Failure<ChangeTenantPlanResponse>(grantResult.Error);
            }
        }

        if (scopeFactory is not null)
        {
            await using var planScope = scopeFactory.CreateAsyncScope();
            var scopedDb = planScope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var scopedSetter = planScope.ServiceProvider.GetRequiredService<ITenantSetter>();
            var scopedOutbox = planScope.ServiceProvider.GetRequiredService<IOutbox>();
            var scopedAudit = planScope.ServiceProvider.GetRequiredService<IAuditLog>();
            using var _ = scopedSetter.BeginScope(tenantIdVo);
            await using var tx = await scopedDb.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var trackedTenant = await scopedDb.Tenants
                .FirstAsync(t => t.Id == tenant.Id, cancellationToken)
                .ConfigureAwait(false);

            trackedTenant.SetPlan(targetPlanCode);

            if (reviewToMarkApplied is not null)
            {
                var trackedReview = await scopedDb.PlanDowngradeReviews
                    .FirstAsync(r => r.Id == reviewToMarkApplied.Id, cancellationToken)
                    .ConfigureAwait(false);
                trackedReview.MarkApplied(operatorId, now);
            }

            var planChangedEvent = new PlanChangedEvent(
                trackedTenant.Id,
                previousPlanCode,
                targetPlanCode,
                trackedTenant.EntitlementsVersion,
                now);

            var envelope = new EventEnvelope<PlanChangedEvent>(
                EventId: Ids.New(),
                Type: PlanChangedEvent.EventTypeName,
                OccurredAt: now,
                TenantId: trackedTenant.Id,
                ProjectId: null,
                ActorId: operatorId,
                CorrelationId: Ids.New(),
                CausationId: null,
                Payload: planChangedEvent);

            await scopedOutbox.PublishAsync(envelope, cancellationToken).ConfigureAwait(false);
            await scopedDb.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            await scopedAudit.WriteAsync(scopedDb.Database.GetDbConnection(), tx.GetDbTransaction(), new AuditEntry(
                TenantId: trackedTenant.Id,
                UserId: operatorId,
                EntityType: "tenant",
                EntityId: trackedTenant.Id,
                Action: reviewToMarkApplied is not null ? "tenant.plan_downgraded" : "tenant.plan_changed",
                Before: JsonSerializer.Serialize(new { PlanCode = previousPlanCode }),
                After: JsonSerializer.Serialize(new { PlanCode = targetPlanCode }),
                Reason: reason,
                ActorType: "operator"), cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

            return Result.Success(new ChangeTenantPlanResponse(
                trackedTenant.Id,
                previousPlanCode,
                targetPlanCode,
                Applied: true,
                Status: PlanChangeOutcomeStatus.Applied,
                ReviewId: reviewToMarkApplied?.Id,
                EntitlementsVersion: trackedTenant.EntitlementsVersion));
        }

        using (tenantSetter.BeginScope(tenantIdVo))
        {
            await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var trackedTenant = await db.Tenants
                .FirstAsync(t => t.Id == tenant.Id, cancellationToken)
                .ConfigureAwait(false);

            trackedTenant.SetPlan(targetPlanCode);

            if (reviewToMarkApplied is not null)
            {
                var trackedReview = await db.PlanDowngradeReviews
                    .FirstAsync(r => r.Id == reviewToMarkApplied.Id, cancellationToken)
                    .ConfigureAwait(false);
                trackedReview.MarkApplied(operatorId, now);
            }

            var planChangedEvent = new PlanChangedEvent(
                trackedTenant.Id,
                previousPlanCode,
                targetPlanCode,
                trackedTenant.EntitlementsVersion,
                now);

            var envelope = new EventEnvelope<PlanChangedEvent>(
                EventId: Ids.New(),
                Type: PlanChangedEvent.EventTypeName,
                OccurredAt: now,
                TenantId: trackedTenant.Id,
                ProjectId: null,
                ActorId: operatorId,
                CorrelationId: Ids.New(),
                CausationId: null,
                Payload: planChangedEvent);

            await outbox.PublishAsync(envelope, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            var conn = db.Database.GetDbConnection();
            var dbTx = tx.GetDbTransaction();
            await auditLog.WriteAsync(conn, dbTx, new AuditEntry(
                TenantId: trackedTenant.Id,
                UserId: operatorId,
                EntityType: "tenant",
                EntityId: trackedTenant.Id,
                Action: reviewToMarkApplied is not null ? "tenant.plan_downgraded" : "tenant.plan_changed",
                Before: JsonSerializer.Serialize(new { PlanCode = previousPlanCode }),
                After: JsonSerializer.Serialize(new { PlanCode = targetPlanCode }),
                Reason: reason,
                ActorType: "operator"), cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

            return Result.Success(new ChangeTenantPlanResponse(
                trackedTenant.Id,
                previousPlanCode,
                targetPlanCode,
                Applied: true,
                Status: PlanChangeOutcomeStatus.Applied,
                ReviewId: reviewToMarkApplied?.Id,
                EntitlementsVersion: trackedTenant.EntitlementsVersion));
        }
    }

    private async Task<IReadOnlyDictionary<string, decimal>> CollectPlanLimitsAsync(
        string planCode,
        CancellationToken cancellationToken)
    {
        var defaults = await db.PlanModuleDefaults
            .AsNoTracking()
            .Where(d => d.PlanCode == planCode && d.Included)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var merged = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in defaults)
        {
            foreach (var kv in OperatorCatalogService.ParseLimits(d.LimitsJson))
            {
                merged[kv.Key] = merged.TryGetValue(kv.Key, out var existing)
                    ? Math.Max(existing, kv.Value)
                    : kv.Value;
            }
        }

        return merged;
    }

    private async Task WriteTenantOperatorAuditAsync(
        Guid tenantId,
        Guid operatorId,
        string entityType,
        Guid? entityId,
        string action,
        object? before,
        object? after,
        string reason,
        CancellationToken cancellationToken)
    {
        var tenantIdVo = TenantId.From(tenantId);
        using var scope = tenantSetter.BeginScope(tenantIdVo);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var conn = db.Database.GetDbConnection();
        var dbTx = tx.GetDbTransaction();
        await auditLog.WriteAsync(conn, dbTx, new AuditEntry(
            TenantId: tenantId,
            UserId: operatorId,
            EntityType: entityType,
            EntityId: entityId,
            Action: action,
            Before: before is null ? null : JsonSerializer.Serialize(before),
            After: after is null ? null : JsonSerializer.Serialize(after),
            Reason: reason,
            ActorType: "operator"), cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
