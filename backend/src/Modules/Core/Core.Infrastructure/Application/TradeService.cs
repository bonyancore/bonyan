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
        bool? isEnabled = null, CancellationToken ct = default)
    {
        var trades = db.Trades.AsNoTracking().AsQueryable();
        if (isEnabled is { } enabled)
        {
            trades = trades.Where(t => t.IsEnabled == enabled);
        }

        var rows = await trades.OrderBy(t => t.SortOrder).ThenBy(t => t.Code).ToListAsync(ct).ConfigureAwait(false);

        return Result.Success<IReadOnlyList<TradeSummary>>([.. rows.Select(ToSummary)]);
    }

    public async Task<Result<TradeSummary>> CreateTradeAsync(
        Guid actorId, CreateTradeRequest request, CancellationToken ct = default)
    {
        if (actorId == Guid.Empty)
        {
            return Fail(Error.Validation("core.actor_id_invalid", "Actor ID cannot be empty."));
        }

        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return Fail(Error.Validation(CoreErrorCodes.TradeCodeRequired, "Trade code is required."));
        }

        if (!tenantContext.HasTenant)
        {
            return Fail(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        }

        if (!TryParseProgressMethod(request.DefaultProgressMethod, out var method, out var methodError))
        {
            return Fail(methodError);
        }

        var code = request.Code.Trim();
        if (await db.Trades.AnyAsync(t => t.Code == code, ct).ConfigureAwait(false))
        {
            return Fail(DuplicateCode(code));
        }

        var unitError = await ValidateUnitsAsync(request.PrimaryUnitCode, request.SecondaryUnitCode, ct)
            .ConfigureAwait(false);
        if (unitError is not null)
        {
            return Fail(unitError);
        }

        var costCodeError = await ValidateDefaultCostCodeAsync(request.DefaultCostCodeId, null, ct)
            .ConfigureAwait(false);
        if (costCodeError is not null)
        {
            return Fail(costCodeError);
        }

        try
        {
            var sortOrder = request.SortOrder
                ?? (await db.Trades.Select(t => (int?)t.SortOrder).MaxAsync(ct).ConfigureAwait(false) ?? 0) + 1;

            var trade = Trade.Create(
                Guid.CreateVersion7(),
                tenantContext.Current,
                code,
                request.NameAr,
                request.NameEn,
                request.PrimaryUnitCode,
                method,
                sortOrder,
                secondaryUnitCode: request.SecondaryUnitCode,
                isOptional: request.IsOptional,
                isTimeRelated: request.IsTimeRelated,
                typicalMeasureText: request.TypicalMeasureText,
                defaultCostCodeId: request.DefaultCostCodeId);

            var now = clock.UtcNow.UtcDateTime;
            trade.CreatedAt = trade.UpdatedAt = now;
            trade.CreatedBy = trade.UpdatedBy = actorId;

            db.Trades.Add(trade);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

            return Result.Success(ToSummary(trade));
        }
        catch (DomainRuleViolation ex)
        {
            return Fail(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateException)
        {
            return Fail(DuplicateCode(code));
        }
    }

    public async Task<Result<TradeSummary>> UpdateTradeAsync(
        Guid id, Guid actorId, UpdateTradeRequest request, uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        if (id == Guid.Empty)
        {
            return Fail(Error.Validation("core.trade_id_invalid", "Trade ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Fail(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        }

        var trade = await db.Trades.SingleOrDefaultAsync(t => t.Id == id, ct).ConfigureAwait(false);
        if (trade is null)
        {
            return Fail(TradeNotFound());
        }

        if (expectedRowVersion.HasValue && trade.RowVersion != expectedRowVersion.Value)
        {
            return Fail(PreconditionFailed(trade.RowVersion));
        }

        if (!TryParseProgressMethod(request.DefaultProgressMethod, out var method, out var methodError))
        {
            return Fail(methodError);
        }

        var unitError = await ValidateUnitsAsync(request.PrimaryUnitCode, request.SecondaryUnitCode, ct)
            .ConfigureAwait(false);
        if (unitError is not null)
        {
            return Fail(unitError);
        }

        var costCodeError = await ValidateDefaultCostCodeAsync(request.DefaultCostCodeId, trade.Id, ct)
            .ConfigureAwait(false);
        if (costCodeError is not null)
        {
            return Fail(costCodeError);
        }

        try
        {
            trade.UpdateDetails(
                request.NameAr,
                request.NameEn,
                request.PrimaryUnitCode,
                method,
                request.SortOrder,
                secondaryUnitCode: request.SecondaryUnitCode,
                typicalMeasureText: request.TypicalMeasureText,
                isTimeRelated: request.IsTimeRelated,
                isOptional: request.IsOptional);
            trade.SetDefaultCostCode(request.DefaultCostCodeId);

            if (request.IsEnabled is { } enabled)
            {
                if (enabled)
                {
                    trade.Enable();
                }
                else
                {
                    // Spec 02 §7.3 trade guards: a trade that work packages or cost codes use stays on.
                    var used = await db.CostCodes.AnyAsync(c => c.TradeId == trade.Id, ct).ConfigureAwait(false)
                        || await db.WorkPackages.AnyAsync(
                            w => w.TradeId == trade.Id && w.Status != WorkPackageStatus.Archived, ct).ConfigureAwait(false);
                    if (used)
                    {
                        return Fail(Error.Conflict(
                            CoreErrorCodes.TradeInUse, $"Trade '{trade.Code}' is in use and cannot be disabled."));
                    }

                    trade.Disable();
                }
            }

            trade.UpdatedAt = clock.UtcNow.UtcDateTime;
            trade.UpdatedBy = actorId;

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(ToSummary(trade));
        }
        catch (DomainRuleViolation ex)
        {
            return Fail(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Fail(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource was modified concurrently. Refresh and retry with the latest ETag."));
        }
    }

    public async Task<Result<TemplateSummary>> CreateTemplateAsync(
        Guid actorId, CreateTradeTemplateRequest request, CancellationToken ct = default)
    {
        if (actorId == Guid.Empty)
        {
            return FailTemplate(Error.Validation("core.actor_id_invalid", "Actor ID cannot be empty."));
        }

        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return FailTemplate(Error.Validation(
                CoreErrorCodes.TemplateCodeRequired, "Template code is required."));
        }

        if (!tenantContext.HasTenant)
        {
            return FailTemplate(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var code = request.Code.Trim();
        if (await db.TradeTemplates.AnyAsync(t => t.Code == code, ct).ConfigureAwait(false))
        {
            return FailTemplate(DuplicateTemplateCode(code));
        }

        var parse = await ParseItemsAsync(request.Items ?? [], 0, ct).ConfigureAwait(false);
        if (parse.IsFailure)
        {
            return FailTemplate(parse.Error);
        }

        if (!TryParseProjectType(request.ProjectType, out var projectType, out var typeError))
        {
            return FailTemplate(typeError);
        }

        try
        {
            var template = TradeTemplate.Create(
                Guid.CreateVersion7(), tenantContext.Current, code, request.NameAr, request.NameEn,
                projectType, request.DescriptionAr, request.DescriptionEn);

            var now = clock.UtcNow.UtcDateTime;
            template.CreatedAt = template.UpdatedAt = now;
            template.CreatedBy = template.UpdatedBy = actorId;
            db.TradeTemplates.Add(template);

            foreach (var (input, scope, method, mode, sortOrder) in parse.Value)
            {
                var item = TradeTemplateItem.Create(
                    Guid.CreateVersion7(), tenantContext.Current, template.Id, input.TradeId,
                    scope, sortOrder, input.IncludeByDefault, method, mode);
                item.CreatedAt = item.UpdatedAt = now;
                item.CreatedBy = item.UpdatedBy = actorId;
                db.TradeTemplateItems.Add(item);
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Success(ToSummary(template));
        }
        catch (DomainRuleViolation ex)
        {
            return FailTemplate(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateException)
        {
            return FailTemplate(DuplicateTemplateCode(code));
        }
    }

    public async Task<Result<TemplateSummary>> UpdateTemplateAsync(
        Guid id, Guid actorId, UpdateTradeTemplateRequest request, uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return FailTemplate(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var template = await db.TradeTemplates.SingleOrDefaultAsync(t => t.Id == id, ct).ConfigureAwait(false);
        if (template is null)
        {
            return FailTemplate(TemplateNotFound());
        }

        if (expectedRowVersion.HasValue && template.RowVersion != expectedRowVersion.Value)
        {
            return FailTemplate(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({template.RowVersion}) does not match the supplied If-Match precondition."));
        }

        if (!TryParseProjectType(request.ProjectType, out var projectType, out var typeError))
        {
            return FailTemplate(typeError);
        }

        try
        {
            template.UpdateDetails(
                request.NameAr, request.NameEn, projectType, request.DescriptionAr, request.DescriptionEn);

            if (request.IsActive is { } active)
            {
                if (active)
                {
                    template.Reactivate();
                }
                else
                {
                    // Spec 02 §7.3: a template a project already uses stays available.
                    var used = await db.ProjectAppliedTemplates.AnyAsync(a => a.TemplateId == template.Id, ct)
                        .ConfigureAwait(false)
                        || await db.Projects.AnyAsync(p => p.TradeTemplateId == template.Id, ct).ConfigureAwait(false);
                    if (used)
                    {
                        return FailTemplate(Error.Conflict(
                            CoreErrorCodes.TemplateInUse, $"Template '{template.Code}' is in use and cannot be disabled."));
                    }

                    template.Deactivate();
                }
            }

            template.UpdatedAt = clock.UtcNow.UtcDateTime;
            template.UpdatedBy = actorId;
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

            return Result.Success(ToSummary(template));
        }
        catch (DomainRuleViolation ex)
        {
            return FailTemplate(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            return FailTemplate(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource was modified concurrently. Refresh and retry with the latest ETag."));
        }
    }

    public async Task<Result<TemplateDetail>> ReplaceTemplateItemsAsync(
        Guid id, Guid actorId, ReplaceTemplateItemsRequest request, uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        static Result<TemplateDetail> Fail(Error error) => Result.Failure<TemplateDetail>(error);

        if (!tenantContext.HasTenant)
        {
            return Fail(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        }

        var template = await db.TradeTemplates.SingleOrDefaultAsync(t => t.Id == id, ct).ConfigureAwait(false);
        if (template is null)
        {
            return Fail(TemplateNotFound());
        }

        if (expectedRowVersion.HasValue && template.RowVersion != expectedRowVersion.Value)
        {
            return Fail(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({template.RowVersion}) does not match the supplied If-Match precondition."));
        }

        var parse = await ParseItemsAsync(request.Items ?? [], 0, ct).ConfigureAwait(false);
        if (parse.IsFailure)
        {
            return Fail(parse.Error);
        }

        var existing = await db.TradeTemplateItems
            .Where(i => i.TemplateId == id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var wantedTrades = parse.Value.Select(x => x.Input.TradeId).ToHashSet();
        var droppedIds = existing.Where(i => !wantedTrades.Contains(i.TradeId)).Select(i => i.Id).ToArray();
        if (droppedIds.Length > 0)
        {
            var inUse = await db.WorkPackages.AsNoTracking()
                .AnyAsync(w => w.TemplateItemId != null && droppedIds.Contains(w.TemplateItemId.Value), ct)
                .ConfigureAwait(false);
            if (inUse)
            {
                return Fail(Error.Validation(
                    CoreErrorCodes.TemplateItemInUse,
                    "An item already created work packages, so it cannot be removed. Deactivate the template instead."));
            }
        }

        try
        {
            var now = clock.UtcNow.UtcDateTime;
            var byTrade = existing.ToDictionary(i => i.TradeId);

            db.TradeTemplateItems.RemoveRange(existing.Where(i => !wantedTrades.Contains(i.TradeId)));

            foreach (var (input, scope, method, mode, sortOrder) in parse.Value)
            {
                if (byTrade.TryGetValue(input.TradeId, out var item))
                {
                    item.UpdateDetails(scope, sortOrder, input.IncludeByDefault, method, mode);
                    item.UpdatedAt = now;
                    item.UpdatedBy = actorId;
                    continue;
                }

                item = TradeTemplateItem.Create(
                    Guid.CreateVersion7(), tenantContext.Current, id, input.TradeId,
                    scope, sortOrder, input.IncludeByDefault, method, mode);
                item.CreatedAt = item.UpdatedAt = now;
                item.CreatedBy = item.UpdatedBy = actorId;
                db.TradeTemplateItems.Add(item);
            }

            template.UpdatedAt = now;
            template.UpdatedBy = actorId;
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

            return await GetTemplateAsync(id, ct).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Fail(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The template was modified concurrently. Refresh and retry with the latest ETag."));
        }
        catch (DbUpdateException)
        {
            return Fail(Error.Conflict(
                CoreErrorCodes.TemplateItemInvalid, "The item list is not valid for this template."));
        }
    }

    private async Task<Result<List<ParsedTemplateItem>>> ParseItemsAsync(
        IReadOnlyList<TemplateItemInput> items, int firstSortOrder, CancellationToken ct)
    {
        var parsed = new List<ParsedTemplateItem>(items.Count);
        var seen = new HashSet<Guid>();

        foreach (var input in items)
        {
            if (input.TradeId == Guid.Empty || !seen.Add(input.TradeId))
            {
                return Result.Failure<List<ParsedTemplateItem>>(Error.Validation(
                    CoreErrorCodes.TemplateItemInvalid, "Each item needs a distinct trade."));
            }
        }

        var tradeIds = seen.ToArray();
        var found = await db.Trades.AsNoTracking()
            .Where(t => tradeIds.Contains(t.Id))
            .Select(t => t.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        if (found.Count != tradeIds.Length)
        {
            return Result.Failure<List<ParsedTemplateItem>>(Error.Validation(
                CoreErrorCodes.TemplateItemTradeUnknown, "An item refers to a trade that does not exist."));
        }

        var index = firstSortOrder;
        foreach (var input in items)
        {
            TemplateItemScope scope;
            try
            {
                scope = TradeEnumExtensions.ParseScope(input.Scope);
            }
            catch (ArgumentOutOfRangeException)
            {
                return Result.Failure<List<ParsedTemplateItem>>(Error.Validation(
                    CoreErrorCodes.TemplateItemInvalid, $"Unknown scope '{input.Scope}'."));
            }

            var mode = CostCodeMode.TradeDefaults;
            if (!string.IsNullOrWhiteSpace(input.CostCodeMode))
            {
                try
                {
                    mode = TradeEnumExtensions.ParseCostCodeMode(input.CostCodeMode);
                }
                catch (ArgumentOutOfRangeException)
                {
                    return Result.Failure<List<ParsedTemplateItem>>(Error.Validation(
                        CoreErrorCodes.TemplateItemInvalid, $"Unknown cost code mode '{input.CostCodeMode}'."));
                }
            }

            ProgressMethod? method = null;
            if (!string.IsNullOrWhiteSpace(input.ProgressMethodOverride))
            {
                if (!TryParseProgressMethod(input.ProgressMethodOverride, out var parsedMethod, out var methodError))
                {
                    return Result.Failure<List<ParsedTemplateItem>>(methodError);
                }

                method = parsedMethod;
            }

            parsed.Add(new ParsedTemplateItem(input, scope, method, mode, input.SortOrder ?? index));
            index++;
        }

        return Result.Success(parsed);
    }

    private static bool TryParseProjectType(string? value, out ProjectType? projectType, out Error error)
    {
        projectType = null;
        error = null!;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        try
        {
            projectType = ProjectEnumExtensions.ParseProjectType(value);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            error = Error.Validation(CoreErrorCodes.ProjectTypeInvalid, "Unknown project type.");
            return false;
        }
    }

    private static Result<TemplateSummary> FailTemplate(Error error) =>
        Result.Failure<TemplateSummary>(error);

    private static Error DuplicateTemplateCode(string code) =>
        Error.Conflict(CoreErrorCodes.TemplateCodeDuplicate, $"Template code '{code}' already exists.");

    private sealed record ParsedTemplateItem(
        TemplateItemInput Input, TemplateItemScope Scope, ProgressMethod? ProgressMethod,
        CostCodeMode CostCodeMode, int SortOrder);

    private static TemplateSummary ToSummary(TradeTemplate t) => new(
        t.Id, t.Code, t.NameAr, t.NameEn, t.ProjectType?.ToDbValue(), t.IsSystem, t.IsActive, t.RowVersion);

    private static TradeSummary ToSummary(Trade t) => new(
        t.Id, t.Code, t.NameAr, t.NameEn, t.PrimaryUnitCode, t.SecondaryUnitCode, t.TypicalMeasureText,
        t.DefaultProgressMethod.ToDbValue(), t.IsTimeRelated, t.IsOptional, t.IsEnabled, t.SortOrder,
        t.DefaultCostCodeId, t.RowVersion);

    // Spec 02 §7.3: the default cost code must be postable and belong to this trade (or to no trade).
    private async Task<Error?> ValidateDefaultCostCodeAsync(Guid? costCodeId, Guid? tradeId, CancellationToken ct)
    {
        if (costCodeId is not { } id)
        {
            return null;
        }

        var code = await db.CostCodes.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new { c.IsPostable, c.IsActive, c.TradeId })
            .SingleOrDefaultAsync(ct)
            .ConfigureAwait(false);

        if (code is null)
        {
            return Error.Validation(CoreErrorCodes.CostCodeNotFound, "Default cost code not found.");
        }

        if (!code.IsPostable || !code.IsActive)
        {
            return Error.Validation(CoreErrorCodes.CostCodeNotPostable, "Default cost code must be active and postable.");
        }

        return tradeId is { } current && code.TradeId is { } owner && owner != current
            ? Error.Validation(CoreErrorCodes.CostCodeNotAllowedForWorkPackage,
                "Default cost code must belong to this trade or to no trade.")
            : null;
    }

    private static bool TryParseProgressMethod(string value, out ProgressMethod method, out Error error)
    {
        try
        {
            method = WorkPackageEnumExtensions.ParseProgressMethod(value);
            error = null!;
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            method = ProgressMethod.Quantity;
            error = Error.Validation(CoreErrorCodes.ProgressMethodInvalid, "Invalid progress method.");
            return false;
        }
    }

    private async Task<Error?> ValidateUnitsAsync(
        string primaryUnitCode, string? secondaryUnitCode, CancellationToken ct)
    {
        var primary = primaryUnitCode?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(primary))
        {
            return Error.Validation(CoreErrorCodes.TradeUnitRequired, "A primary unit is required.");
        }

        if (!await db.Units.AnyAsync(u => u.Code == primary, ct).ConfigureAwait(false))
        {
            return Error.Validation(CoreErrorCodes.TradeUnitUnknown, $"Unit '{primary}' does not exist.");
        }

        if (!string.IsNullOrWhiteSpace(secondaryUnitCode))
        {
            var secondary = secondaryUnitCode.Trim().ToLowerInvariant();
            if (secondary == primary)
            {
                return Error.Validation(
                    CoreErrorCodes.TradeUnitUnknown, "The secondary unit must differ from the primary unit.");
            }

            if (!await db.Units.AnyAsync(u => u.Code == secondary, ct).ConfigureAwait(false))
            {
                return Error.Validation(CoreErrorCodes.TradeUnitUnknown, $"Unit '{secondary}' does not exist.");
            }
        }

        return null;
    }

    private static Result<TradeSummary> Fail(Error error) => Result.Failure<TradeSummary>(error);

    private static Error DuplicateCode(string code) =>
        Error.Conflict(CoreErrorCodes.TradeCodeDuplicate, $"Trade code '{code}' already exists.");

    private static Error TradeNotFound() =>
        Error.NotFound(CoreErrorCodes.TradeNotFound, "Trade not found.");

    private static Error PreconditionFailed(uint currentRowVersion) =>
        Error.PreconditionFailed(
            "concurrency.precondition_failed",
            $"The resource current version ({currentRowVersion}) does not match the supplied If-Match precondition.");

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

        return Result.Success<IReadOnlyList<TemplateSummary>>([.. rows.Select(ToSummary)]);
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
    /// BR-COR-32. The idempotency key is (template item, zone), archived work packages included, so an
    /// archived one is never brought back. A slot already held by a live top-level work package of the
    /// same trade and zone is skipped too.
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

        var options = request.Options ?? new ApplyTemplateOptions();
        var areaTypes = new HashSet<ZoneType>();
        foreach (var value in options.ZoneTypes is { Count: > 0 } requested ? requested : ["area"])
        {
            if (!Enum.TryParse<ZoneType>(value, ignoreCase: true, out var zoneType) || !Enum.IsDefined(zoneType))
            {
                return Fail(Error.Validation(CoreErrorCodes.TemplateZoneInvalid, "Unknown zone type."));
            }

            areaTypes.Add(zoneType);
        }

        var zones = await db.Zones.AsNoTracking()
            .Where(z => z.ProjectId == projectId && z.Status == ZoneStatus.Active)
            .OrderBy(z => z.Path)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // Chosen zones include everything beneath them, so picking a building also picks its floors.
        if (options.ZoneIds is { Count: > 0 } zoneIds)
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
        if (items.Count == 0)
        {
            return Fail(Error.Validation(CoreErrorCodes.TemplateEmpty, "The template has no items."));
        }

        var selected = items.Where(x => IsSelected(x.Item, x.Trade, options)).ToList();

        var existing = await db.WorkPackages.AsNoTracking()
            .Where(w => w.ProjectId == projectId)
            .Select(w => new { w.TradeId, w.ZoneId, w.ParentId, w.TemplateItemId, w.Status, w.Code })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var applied = existing.Where(w => w.TemplateItemId != null)
            .Select(w => (w.TemplateItemId!.Value, w.ZoneId))
            .ToHashSet();
        var occupied = existing.Where(w => w.ParentId == null && w.Status != WorkPackageStatus.Archived)
            .Select(w => (w.TradeId, w.ZoneId))
            .ToHashSet();
        var codes = existing.Select(w => w.Code).ToHashSet(StringComparer.Ordinal);

        // BR-COR-21: only active, postable codes of the trade.
        var tradeIds = selected.Select(x => x.Trade.Id).ToArray();
        var costCodes = (await db.CostCodes.AsNoTracking()
                .Where(c => c.IsActive && c.IsPostable && c.TradeId != null && tradeIds.Contains(c.TradeId.Value))
                .OrderBy(c => c.Code)
                .Select(c => new { TradeId = c.TradeId!.Value, c.Id })
                .ToListAsync(ct)
                .ConfigureAwait(false))
            .ToLookup(c => c.TradeId, c => c.Id);

        var warnings = new List<ApplyTemplateWarning>();
        var created = 0;
        var skipped = 0;
        var now = clock.UtcNow;

        try
        {
            foreach (var (item, trade) in selected)
            {
                var targets = TargetZones(item.Scope, zones, areaTypes).ToList();
                if (targets.Count == 0)
                {
                    warnings.Add(new ApplyTemplateWarning(
                        CoreErrorCodes.TemplateItemNoZone, trade.Id, trade.Code, item.Scope.ToDbValue()));
                    continue;
                }

                foreach (var zone in targets)
                {
                    if (applied.Contains((item.Id, zone?.Id)) || !occupied.Add((trade.Id, zone?.Id)))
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
                        WorkPackageCodes.Next(trade.Code, zone?.Code, codes),
                        zone is null ? trade.NameAr : $"{trade.NameAr} - {zone.NameAr}",
                        zone is null ? trade.NameEn : $"{trade.NameEn} - {zone.NameEn ?? zone.Code}",
                        item.ProgressMethodOverride ?? trade.DefaultProgressMethod,
                        trade.IsTimeRelated,
                        zoneId: zone?.Id,
                        defaultUnitCode: trade.PrimaryUnitCode,
                        templateItemId: item.Id);
                    workPackage.CreatedAt = workPackage.UpdatedAt = now.UtcDateTime;
                    workPackage.CreatedBy = workPackage.UpdatedBy = actorId;
                    db.WorkPackages.Add(workPackage);

                    Guid[] linked = item.CostCodeMode == CostCodeMode.TradeDefaults ? [.. costCodes[trade.Id]] : [];
                    db.WorkPackageCostCodes.AddRange(linked.Select(costCodeId => WorkPackageCostCode.Create(
                        Guid.CreateVersion7(), tenantId, workPackage.Id, costCodeId)));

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
                                IsTimeRelated: workPackage.IsTimeRelated,
                                CostCodeIds: linked),
                            projectId: projectId,
                            actorId: actorId,
                            cancellationToken: ct)
                        .ConfigureAwait(false);
                    created++;
                }
            }

            var applyRun = ProjectAppliedTemplate.Create(
                Guid.CreateVersion7(), tenantId, projectId, template.Id, now, actorId, created, skipped);
            db.ProjectAppliedTemplates.Add(applyRun);

            project.RecordAppliedTemplate(template.Id);
            project.UpdatedAt = now.UtcDateTime;
            project.UpdatedBy = actorId;

            // The step is complete only once the project really has a work package.
            if (created > 0 || occupied.Count > 0)
            {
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
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            return Result.Success(new ApplyTemplateResult(
                applyRun.Id, projectId, template.Id, created, skipped, warnings));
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

        static Result<ApplyTemplateResult> Fail(Error error) => Result.Failure<ApplyTemplateResult>(error);
    }

    public async Task<Result<ReadinessSummary>> GetReadinessAsync(Guid projectId, CancellationToken ct = default)
    {
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<ReadinessSummary>(Error.NotFound(
                CoreErrorCodes.ProjectNotFound, "Project not found."));
        }

        var rows = await db.ProjectReadinessChecks.AsNoTracking()
            .Where(c => c.ProjectId == projectId)
            .OrderBy(c => c.CheckKey)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // Nothing cached yet: answer from a live evaluation, without writing on a GET.
        if (rows.Count == 0)
        {
            return Result.Success(ToSummary(await readiness.EvaluateAsync(projectId, ct).ConfigureAwait(false)));
        }

        var blocked = rows.Any(r => r.IsBlocker);
        return Result.Success(new ReadinessSummary(
            CanActivate: !blocked,
            HasBlockers: blocked,
            Checks: [.. rows.Select(r => new ReadinessCheckResult(
                r.CheckKey, r.StepKey, r.Severity, r.Result, r.MessageCode, r.IsBlocker))]));
    }

    private static ReadinessSummary ToSummary(ReadinessResult result) => new(
        CanActivate: result.Blockers.Count == 0,
        HasBlockers: result.Blockers.Count > 0,
        Checks: [.. result.Checks
            .OrderBy(c => c.Check.CheckKey, StringComparer.Ordinal)
            .Select(c => new ReadinessCheckResult(
                c.Check.CheckKey, c.Check.StepKey, c.Check.Severity, c.Check.Result, c.Check.MessageCode, c.IsBlocker))]);

    public async Task<Result<ReadinessSummary>> EvaluateReadinessAsync(
        Guid projectId, Guid actorId, CancellationToken ct = default)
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
        if (result.Checks.Any(c => c.Check.MessageCode == "core.checklist.provider_unavailable"))
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<ReadinessSummary>(Error.Failure(
                CoreErrorCodes.ReadinessProviderUnavailable,
                "One or more readiness providers are unavailable."));
        }

        try
        {
            await ReadinessCache.StageAsync(db, tenantContext.Current, projectId, result, clock.UtcNow, ct)
                .ConfigureAwait(false);
            await ReadinessCache.CompleteStepsAsync(
                    db, tenantContext.Current, projectId, result, actorId, clock.UtcNow, ct)
                .ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Another request refreshed the cache at the same time; the evaluation itself is still good.
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
        }

        return Result.Success(ToSummary(result));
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
                ? new SetupStepSummary(key, row.Status, row.CompletedAt, row.SkipReason)
                : new SetupStepSummary(key, SetupStepStatuses.NotStarted, null))]);
    }

    public async Task<Result<IReadOnlyList<SetupStepSummary>>> ChangeSetupStepAsync(
        Guid projectId, Guid actorId, string stepKey, string action, string? reason = null,
        CancellationToken ct = default)
    {
        static Result<IReadOnlyList<SetupStepSummary>> Invalid(string code, string message) =>
            Result.Failure<IReadOnlyList<SetupStepSummary>>(Error.Validation(code, message));

        if (!SetupSteps.All.Contains(stepKey))
        {
            return Invalid(CoreErrorCodes.SetupStepInvalid, "Unknown setup step.");
        }

        var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == projectId, ct).ConfigureAwait(false);
        if (project is null)
        {
            return Result.Failure<IReadOnlyList<SetupStepSummary>>(Error.NotFound(
                CoreErrorCodes.ProjectNotFound, "Project not found."));
        }

        if (project.Status is not (ProjectStatus.Draft or ProjectStatus.Setup))
        {
            return Invalid(CoreErrorCodes.ProjectInvalidTransition, "Setup steps can only change before activation.");
        }

        var rows = await db.ProjectSetupSteps
            .Where(s => s.ProjectId == projectId)
            .ToDictionaryAsync(s => s.StepKey, ct)
            .ConfigureAwait(false);

        ProjectSetupStep Row(string key)
        {
            if (!rows.TryGetValue(key, out var row))
            {
                row = ProjectSetupStep.Create(Guid.CreateVersion7(), project.TenantId, projectId, key);
                db.ProjectSetupSteps.Add(row);
                rows.Add(key, row);
            }

            return row;
        }

        var now = clock.UtcNow;
        var step = Row(stepKey);
        switch (action)
        {
            case "complete":
                if (stepKey == SetupSteps.Review && Row(SetupSteps.Details).Status != SetupStepStatuses.Complete)
                {
                    return Invalid(CoreErrorCodes.SetupStepBlocked, "Complete the details step before the review.");
                }

                step.Complete(actorId, now);
                break;
            case "skip":
                if (!ProjectSetupStep.SkippableSteps.Contains(stepKey))
                {
                    return Invalid(CoreErrorCodes.SetupStepNotSkippable, "This step cannot be skipped.");
                }

                if (string.IsNullOrWhiteSpace(reason))
                {
                    return Invalid(CoreErrorCodes.ProjectReasonRequired, "A reason is required to skip a step.");
                }

                step.Skip(reason);
                break;
            case "reopen":
                step.MarkInProgress();
                // The review rests on the details, so reopening them reopens it too.
                if (stepKey == SetupSteps.Details && rows.TryGetValue(SetupSteps.Review, out var review)
                    && review.Status == SetupStepStatuses.Complete)
                {
                    review.MarkInProgress();
                }

                break;
            default:
                return Invalid(CoreErrorCodes.SetupStepInvalid, "Unknown setup action.");
        }

        project.SetCurrentSetupStep(SetupSteps.All.FirstOrDefault(key =>
            !rows.TryGetValue(key, out var row)
            || row.Status is not (SetupStepStatuses.Complete or SetupStepStatuses.Skipped)) ?? SetupSteps.Review);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return await GetSetupStepsAsync(projectId, ct).ConfigureAwait(false);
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

    // An explicit trade list wins; otherwise the default items, plus optional trades on request.
    // A trade the tenant disabled is left out, except an optional one the template or caller asks for.
    private static bool IsSelected(TradeTemplateItem item, Trade trade, ApplyTemplateOptions options)
    {
        var wanted = options.TradeIds is { Count: > 0 } tradeIds
            ? tradeIds.Contains(trade.Id)
            : item.IncludeByDefault || (options.IncludeOptionalTrades && trade.IsOptional);

        return wanted && (trade.IsEnabled || trade.IsOptional);
    }

    private static IEnumerable<ProjectZone?> TargetZones(
        TemplateItemScope scope, List<ProjectZone> zones, HashSet<ZoneType> areaTypes) =>
        scope switch
        {
            TemplateItemScope.Project => (IEnumerable<ProjectZone?>)new ProjectZone?[] { null },
            TemplateItemScope.PerBuilding => zones.Where(z => z.ZoneType == ZoneType.Building),
            TemplateItemScope.PerFloor => zones.Where(z => z.ZoneType == ZoneType.Floor),
            TemplateItemScope.PerZoneTypeArea => zones.Where(z => areaTypes.Contains(z.ZoneType)),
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
