using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Core.Application;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Trades;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Core.Domain.Zones;
using Construction.Core.Infrastructure.Persistence;
using Construction.Core.Infrastructure.Readiness;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Application;

internal sealed class TradeService(
    CoreDbContext db,
    IOutbox outbox,
    IClock clock,
    ITenantContext tenantContext,
    ProjectReadinessEvaluator readiness) : ITradeService
{
    public async Task<Result<IReadOnlyList<TradeSummary>>> ListTradesAsync(
        bool? isActive = null, CancellationToken ct = default)
    {
        var trades = db.Trades.AsNoTracking().AsQueryable();
        if (isActive is { } active)
        {
            trades = trades.Where(t => t.IsActive == active);
        }

        var rows = await trades.OrderBy(t => t.SortOrder).ThenBy(t => t.Code).ToListAsync(ct).ConfigureAwait(false);

        return Result.Success<IReadOnlyList<TradeSummary>>([.. rows.Select(t => new TradeSummary(
            t.Id, t.Code, t.NameAr, t.NameEn, t.PrimaryUnitCode,
            t.DefaultProgressMethod.ToDbValue(), t.IsOptional, t.IsActive))]);
    }

    public async Task<Result<IReadOnlyList<TemplateSummary>>> ListTemplatesAsync(
        string? projectType = null, CancellationToken ct = default)
    {
        var templates = db.TradeTemplates.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(projectType))
        {
            ProjectType type;
            try
            {
                type = ProjectEnumExtensions.ParseProjectType(projectType);
            }
            catch (ArgumentOutOfRangeException)
            {
                return Result.Failure<IReadOnlyList<TemplateSummary>>(Error.Validation(
                    CoreErrorCodes.ProjectTypeInvalid, "Unknown project type."));
            }

            // A template without a project type suits every project.
            templates = templates.Where(t => t.ProjectType == null || t.ProjectType == type);
        }

        var rows = await templates.OrderBy(t => t.Code).ToListAsync(ct).ConfigureAwait(false);

        return Result.Success<IReadOnlyList<TemplateSummary>>([.. rows.Select(t => new TemplateSummary(
            t.Id, t.Code, t.NameAr, t.NameEn, t.ProjectType?.ToDbValue(), t.IsSystem, t.IsActive))]);
    }

    public async Task<Result<TemplateDetail>> GetTemplateAsync(Guid templateId, CancellationToken ct = default)
    {
        var template = await db.TradeTemplates.AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == templateId, ct)
            .ConfigureAwait(false);
        if (template is null)
        {
            return Result.Failure<TemplateDetail>(TemplateNotFound());
        }

        var items = await LoadItems(templateId, ct).ConfigureAwait(false);

        return Result.Success(new TemplateDetail(
            template.Id, template.Code, template.NameAr, template.NameEn,
            template.ProjectType?.ToDbValue(), template.DescriptionAr, template.DescriptionEn,
            template.IsSystem, template.IsActive,
            [.. items.Select(x => new TemplateItemSummary(
                x.Item.Id, x.Trade.Id, x.Trade.Code, x.Trade.NameAr, x.Trade.NameEn,
                x.Item.Scope.ToDbValue(), x.Item.IncludeByDefault, x.Trade.IsOptional,
                x.Item.ProgressMethodOverride?.ToDbValue(), x.Item.CostCodeMode.ToDbValue(), x.Item.SortOrder))]));
    }

    /// <summary>
    /// BR-COR-32. The idempotency key is (project, trade, zone): a top-level work package that already
    /// occupies it, archived ones included, is skipped, so applying twice creates nothing new.
    /// </summary>
    public async Task<Result<ApplyTemplateResult>> ApplyTemplateAsync(
        Guid projectId, Guid actorId, ApplyTemplateRequest request, CancellationToken ct = default)
    {
        if (projectId == Guid.Empty || actorId == Guid.Empty)
        {
            return Fail(Error.Validation("core.project_identity_invalid", "Project or actor ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Fail(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        }

        var tenantId = tenantContext.Current;
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        // Serialise with other applies and work package creates on this project (codes and slots).
        if (db.Database.IsNpgsql())
        {
            await db.Database
                .ExecuteSqlInterpolatedAsync($"SELECT 1 FROM core.projects WHERE id = {projectId} FOR UPDATE", ct)
                .ConfigureAwait(false);
        }

        var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == projectId, ct).ConfigureAwait(false);
        if (project is null)
        {
            return Fail(Error.NotFound(CoreErrorCodes.ProjectNotFound, "Project not found."));
        }

        if (project.Status is ProjectStatus.Closed or ProjectStatus.Cancelled)
        {
            return Fail(Error.Validation(CoreErrorCodes.ProjectClosed, "The project is closed or cancelled."));
        }

        var template = await db.TradeTemplates.AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == request.TemplateId, ct)
            .ConfigureAwait(false);
        if (template is null)
        {
            return Fail(TemplateNotFound());
        }

        if (!template.IsActive)
        {
            return Fail(Error.Validation(CoreErrorCodes.TemplateInactive, "The template is not active."));
        }

        var zones = await db.Zones.AsNoTracking()
            .Where(z => z.ProjectId == projectId && z.Status == ZoneStatus.Active)
            .OrderBy(z => z.Path)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // Chosen zones include everything beneath them, so picking a building also picks its floors.
        if (request.ZoneIds is { Count: > 0 } zoneIds)
        {
            if (zones.Count(z => zoneIds.Contains(z.Id)) != zoneIds.Distinct().Count())
            {
                return Fail(Error.Validation(
                    CoreErrorCodes.TemplateZoneInvalid, "A zone is not an active zone of this project."));
            }

            var byId = zones.ToDictionary(z => z.Id);
            zones = [.. zones.Where(z => IsWithin(z, zoneIds, byId))];
        }

        var items = await LoadItems(template.Id, ct).ConfigureAwait(false);
        var selected = items.Where(x => x.Trade.IsActive && IsSelected(x.Item, x.Trade, request)).ToList();

        var existing = (await db.WorkPackages.AsNoTracking()
                .Where(w => w.ProjectId == projectId && w.ParentId == null)
                .Select(w => new { w.TradeId, w.ZoneId })
                .ToListAsync(ct)
                .ConfigureAwait(false))
            .Select(w => (w.TradeId, w.ZoneId))
            .ToHashSet();

        var sequence = await db.WorkPackages.CountAsync(w => w.ProjectId == projectId, ct).ConfigureAwait(false);
        var created = 0;
        var skipped = 0;
        var now = clock.UtcNow;

        try
        {
            foreach (var (item, trade) in selected)
            {
                foreach (var zone in TargetZones(item.Scope, zones))
                {
                    if (!existing.Add((trade.Id, zone?.Id)))
                    {
                        skipped++;
                        continue;
                    }

                    var workPackage = WorkPackage.Create(
                        Guid.CreateVersion7(),
                        tenantId,
                        projectId,
                        project.Status,
                        trade.Id,
                        $"{project.Code}-WP-{++sequence:D3}",
                        zone is null ? trade.NameAr : $"{trade.NameAr} - {zone.NameAr}",
                        zone is null ? trade.NameEn : $"{trade.NameEn} - {zone.NameEn ?? zone.Code}",
                        item.ProgressMethodOverride ?? trade.DefaultProgressMethod,
                        isTimeRelated: false,
                        zoneId: zone?.Id,
                        defaultUnitCode: trade.PrimaryUnitCode);
                    workPackage.CreatedAt = workPackage.UpdatedAt = now.UtcDateTime;
                    workPackage.CreatedBy = workPackage.UpdatedBy = actorId;
                    db.WorkPackages.Add(workPackage);

                    await outbox.PublishAsync(
                            new WorkPackageCreatedV1(
                                WorkPackageId: workPackage.Id,
                                ProjectId: projectId,
                                TradeId: workPackage.TradeId,
                                ZoneId: workPackage.ZoneId,
                                Code: workPackage.Code,
                                NameAr: workPackage.NameAr,
                                Status: workPackage.Status.ToDbValue(),
                                ProgressMethod: workPackage.ProgressMethod.ToDbValue(),
                                IsTimeRelated: workPackage.IsTimeRelated),
                            projectId: projectId,
                            actorId: actorId,
                            cancellationToken: ct)
                        .ConfigureAwait(false);
                    created++;
                }
            }

            db.ProjectAppliedTemplates.Add(ProjectAppliedTemplate.Create(
                Guid.CreateVersion7(), tenantId, projectId, template.Id, now, actorId, created, skipped));

            project.RecordAppliedTemplate(template.Id);
            project.UpdatedAt = now.UtcDateTime;
            project.UpdatedBy = actorId;

            var step = await db.ProjectSetupSteps
                .SingleOrDefaultAsync(s => s.ProjectId == projectId && s.StepKey == SetupSteps.Template, ct)
                .ConfigureAwait(false);
            if (step is null)
            {
                // Projects created before the setup steps existed have no rows yet.
                step = ProjectSetupStep.Create(Guid.CreateVersion7(), tenantId, projectId, SetupSteps.Template);
                db.ProjectSetupSteps.Add(step);
            }

            step.Complete(actorId, now);

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
        catch (DomainRuleViolation ex)
        {
            return Fail(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Fail(Error.Conflict(
                "concurrency.conflict", "The project changed while the template was applied. Retry."));
        }

        return Result.Success(new ApplyTemplateResult(projectId, template.Id, created, skipped));

        static Result<ApplyTemplateResult> Fail(Error error) => Result.Failure<ApplyTemplateResult>(error);
    }

    public async Task<Result<ReadinessSummary>> EvaluateReadinessAsync(
        Guid projectId, CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ReadinessSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<ReadinessSummary>(Error.NotFound(
                CoreErrorCodes.ProjectNotFound, "Project not found."));
        }

        var result = await readiness.EvaluateAsync(projectId, ct).ConfigureAwait(false);

        try
        {
            await ReadinessCache.StageAsync(db, tenantContext.Current, projectId, result, clock.UtcNow, ct)
                .ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Another request refreshed the cache at the same time; the evaluation itself is still good.
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
        }

        return Result.Success(new ReadinessSummary(
            CanActivate: result.Blockers.Count == 0,
            HasBlockers: result.Blockers.Count > 0,
            Checks: [.. result.Checks.Select(c => new ReadinessCheckResult(
                c.Check.CheckKey, c.Check.Severity, c.Check.Result, c.Check.MessageCode, c.IsBlocker))]));
    }

    public async Task<Result<IReadOnlyList<SetupStepSummary>>> GetSetupStepsAsync(
        Guid projectId, CancellationToken ct = default)
    {
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<IReadOnlyList<SetupStepSummary>>(Error.NotFound(
                CoreErrorCodes.ProjectNotFound, "Project not found."));
        }

        var rows = await db.ProjectSetupSteps.AsNoTracking()
            .Where(s => s.ProjectId == projectId)
            .ToDictionaryAsync(s => s.StepKey, ct)
            .ConfigureAwait(false);

        // Wizard order. A project without a stored row has not started that step.
        return Result.Success<IReadOnlyList<SetupStepSummary>>([.. SetupSteps.All.Select(key =>
            rows.TryGetValue(key, out var row)
                ? new SetupStepSummary(key, row.Status, row.CompletedAt)
                : new SetupStepSummary(key, SetupStepStatuses.NotStarted, null))]);
    }

    private async Task<List<(TradeTemplateItem Item, Trade Trade)>> LoadItems(Guid templateId, CancellationToken ct)
    {
        var rows = await db.TradeTemplateItems.AsNoTracking()
            .Where(i => i.TemplateId == templateId)
            .Join(db.Trades.AsNoTracking(), i => i.TradeId, t => t.Id, (i, t) => new { Item = i, Trade = t })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return [.. rows.OrderBy(r => r.Item.SortOrder).ThenBy(r => r.Trade.Code, StringComparer.Ordinal)
            .Select(r => (r.Item, r.Trade))];
    }

    // An explicit trade list wins. Otherwise: default items, and optional trades only on request.
    private static bool IsSelected(TradeTemplateItem item, Trade trade, ApplyTemplateRequest request)
    {
        if (request.TradeIds is { Count: > 0 } tradeIds)
        {
            return tradeIds.Contains(trade.Id);
        }

        return trade.IsOptional ? request.IncludeOptionalTrades : item.IncludeByDefault;
    }

    private static IEnumerable<ProjectZone?> TargetZones(TemplateItemScope scope, List<ProjectZone> zones) =>
        scope switch
        {
            TemplateItemScope.Project => (IEnumerable<ProjectZone?>)new ProjectZone?[] { null },
            TemplateItemScope.PerBuilding => zones.Where(z => z.ZoneType == ZoneType.Building),
            TemplateItemScope.PerFloor => zones.Where(z => z.ZoneType == ZoneType.Floor),
            TemplateItemScope.PerZoneTypeArea => zones.Where(z => z.ZoneType == ZoneType.Area),
            _ => []
        };

    private static bool IsWithin(ProjectZone zone, List<Guid> roots, Dictionary<Guid, ProjectZone> byId)
    {
        for (var current = zone; ;)
        {
            if (roots.Contains(current.Id))
            {
                return true;
            }

            if (current.ParentId is not { } parentId || !byId.TryGetValue(parentId, out var parent))
            {
                return false;
            }

            current = parent;
        }
    }

    private static Error TemplateNotFound() =>
        Error.NotFound(CoreErrorCodes.TemplateNotFound, "Trade template not found.");
}
