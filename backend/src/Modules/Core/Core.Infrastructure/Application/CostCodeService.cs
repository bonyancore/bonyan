using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Persistence;
using Construction.Core.Infrastructure.Telemetry;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Construction.Core.Infrastructure.Application;

internal sealed class CostCodeService(
    CoreDbContext db,
    IClock clock,
    ITenantContext tenantContext,
    ILogger<CostCodeService> logger,
    IOutbox outbox,
    ReferenceUsageChecker? usageChecker = null) : ICostCodeService
{
    private readonly ReferenceUsageChecker _usage = usageChecker ?? ReferenceUsageChecker.None;

    public async Task<Result<IReadOnlyList<ReferenceUsage>>> GetUsageAsync(Guid id, CancellationToken ct = default)
    {
        var code = await GetAsync(id, ct).ConfigureAwait(false);
        return code.IsFailure
            ? Result.Failure<IReadOnlyList<ReferenceUsage>>(code.Error)
            : await _usage.CheckAsync(ReferenceEntityTypes.CostCode, id, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// BR-COR-23: moves an unused code with its descendants. The dotted code and the path are rewritten
    /// from the new parent.
    /// </summary>
    public async Task<Result<CostCodeSummary>> MoveAsync(
        Guid id,
        Guid actorId,
        MoveCostCodeRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<CostCodeSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        var all = await db.CostCodes.ToListAsync(ct).ConfigureAwait(false);
        var node = all.SingleOrDefault(c => c.Id == id);
        if (node is null)
        {
            return Result.Failure<CostCodeSummary>(Error.NotFound(
                CoreErrorCodes.CostCodeNotFound, "Cost code not found."));
        }

        if (expectedRowVersion.HasValue && node.RowVersion != expectedRowVersion.Value)
        {
            return Result.Failure<CostCodeSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({node.RowVersion}) does not match the supplied If-Match precondition."));
        }

        // Parents come before their children, so new codes can be derived in order.
        var subtree = new List<CostCode> { node };
        for (var i = 0; i < subtree.Count; i++)
        {
            subtree.AddRange(all.Where(c => c.ParentId == subtree[i].Id));
        }

        CostCode? parent = null;
        if (request.NewParentId is { } parentId)
        {
            if (subtree.Any(c => c.Id == parentId))
            {
                return Result.Failure<CostCodeSummary>(Error.Validation(
                    CoreErrorCodes.CostCodeCycle, "A cost code cannot be moved under itself or its descendants."));
            }

            parent = all.SingleOrDefault(c => c.Id == parentId);
            if (parent is null)
            {
                return Result.Failure<CostCodeSummary>(Error.NotFound(
                    CoreErrorCodes.CostCodeNotFound, "Target parent cost code not found."));
            }

            if (!parent.IsActive)
            {
                return Result.Failure<CostCodeSummary>(Error.Validation(
                    CoreErrorCodes.CostCodeInactive, "The target parent is inactive."));
            }

            if (parent.IsPostable)
            {
                return Result.Failure<CostCodeSummary>(Error.Validation(
                    CoreErrorCodes.CostCodeIsPostable, "A postable cost code cannot have children."));
            }
        }

        var levelDelta = (parent?.Level + 1 ?? CostCodeHierarchy.MinLevel) - node.Level;
        if (subtree.Max(c => c.Level) + levelDelta > CostCodeHierarchy.MaxLevel)
        {
            return Result.Failure<CostCodeSummary>(Error.Validation(
                CoreErrorCodes.CostCodeLevelInvalid,
                $"Cost code hierarchy cannot exceed {CostCodeHierarchy.MaxLevel} levels."));
        }

        foreach (var item in subtree)
        {
            var usage = await _usage.CheckAsync(ReferenceEntityTypes.CostCode, item.Id, ct).ConfigureAwait(false);
            if (usage.IsFailure)
            {
                return Result.Failure<CostCodeSummary>(usage.Error);
            }

            if (usage.Value.Any(u => u.UsageCount > 0 || u.OpenCount > 0))
            {
                return Result.Failure<CostCodeSummary>(Error.Conflict(
                    CoreErrorCodes.CostCodeInUse, $"Cost code '{item.Code}' is already used and cannot be moved."));
            }
        }

        var newCodes = new Dictionary<Guid, string> { [node.Id] = ChildCode(parent, Segment(node.Code)) };
        foreach (var item in subtree.Skip(1))
        {
            newCodes[item.Id] = $"{newCodes[item.ParentId!.Value]}{CostCodeHierarchy.PathSeparator}{Segment(item.Code)}";
        }

        var moving = subtree.Select(c => c.Id).ToHashSet();
        var codes = newCodes.Values.ToHashSet(StringComparer.Ordinal);
        if (codes.Count != newCodes.Count || all.Any(c => !moving.Contains(c.Id) && codes.Contains(c.Code)))
        {
            return Result.Failure<CostCodeSummary>(Error.Conflict(
                CoreErrorCodes.CostCodeCodeDuplicate, "The move would produce a code that already exists."));
        }

        var now = clock.UtcNow.UtcDateTime;
        try
        {
            foreach (var item in subtree)
            {
                var newParentId = item.Id == node.Id ? request.NewParentId : item.ParentId;
                item.Reparent(newParentId, newCodes[item.Id], item.Level + levelDelta);
                item.UpdatedAt = now;
                item.UpdatedBy = actorId;
                await PublishUpdated(item, ["parentId", "code", "path"], actorId, ct).ConfigureAwait(false);
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<CostCodeSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource was modified concurrently. Refresh and retry with the latest ETag."));
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<CostCodeSummary>(Error.Validation(ex.Code, ex.Message));
        }

        return Result.Success(ToSummary(node));
    }

    /// <summary>The code of a child is its parent's code, a dot, and its own segment (code = path).</summary>
    private static string ChildCode(CostCode? parent, string code)
    {
        if (parent is null)
        {
            return code;
        }

        var prefix = $"{parent.Code}{CostCodeHierarchy.PathSeparator}";
        return code.StartsWith(prefix, StringComparison.Ordinal) ? code : prefix + code;
    }

    private static string Segment(string code)
    {
        var separator = $"{CostCodeHierarchy.PathSeparator}";
        var index = code.LastIndexOf(separator, StringComparison.Ordinal);
        return index < 0 ? code : code[(index + separator.Length)..];
    }

    private Task PublishUpdated(CostCode code, string[] changedFields, Guid? actorId, CancellationToken ct) =>
        outbox.PublishAsync(
            new CostCodeUpdatedV1(code.Id, changedFields, code.IsActive, code.IsPostable, code.Path),
            actorId: actorId,
            cancellationToken: ct);

    public async Task<Result<IReadOnlyList<CostCodeSummary>>> ListAsync(
        Guid? parentId = null,
        bool? isActive = null,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<CostCodeSummary>>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var query = db.CostCodes.AsNoTracking();

        if (parentId.HasValue)
        {
            query = query.Where(c => c.ParentId == parentId.Value);
        }

        if (isActive.HasValue)
        {
            query = query.Where(c => c.IsActive == isActive.Value);
        }

        var codes = await query
            .OrderBy(c => c.Level)
            .ThenBy(c => c.Path)
            .ThenBy(c => c.SortOrder)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<CostCodeSummary>>(codes.Select(ToSummary).ToArray());
    }

    public async Task<Result<IReadOnlyList<CostCodeSummary>>> GetTreeAsync(CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<CostCodeSummary>>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var codes = await db.CostCodes
            .AsNoTracking()
            .OrderBy(c => c.Level)
            .ThenBy(c => c.Path)
            .ThenBy(c => c.SortOrder)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<CostCodeSummary>>(codes.Select(ToSummary).ToArray());
    }

    public async Task<Result<CostCodeSummary>> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<CostCodeSummary>(Error.Validation(
                "core.cost_code_id_invalid", "Cost code ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<CostCodeSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var code = await db.CostCodes
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == id, ct)
            .ConfigureAwait(false);

        return code is null
            ? Result.Failure<CostCodeSummary>(Error.NotFound(
                CoreErrorCodes.CostCodeNotFound, "Cost code not found."))
            : Result.Success(ToSummary(code));
    }

    public async Task<Result<CostCodeSummary>> CreateAsync(
        Guid actorId,
        CreateCostCodeRequest request,
        CancellationToken ct = default)
    {
        if (actorId == Guid.Empty)
        {
            return Result.Failure<CostCodeSummary>(Error.Validation(
                "core.actor_id_invalid", "Actor ID cannot be empty."));
        }

        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return Result.Failure<CostCodeSummary>(Error.Validation(
                CoreErrorCodes.CostCodeCodeRequired, "Cost code is required."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<CostCodeSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var normalizedCode = request.Code.Trim();

        CostCode? parent = null;
        var level = CostCodeHierarchy.MinLevel;

        if (request.ParentId.HasValue)
        {
            parent = await db.CostCodes
                .SingleOrDefaultAsync(c => c.Id == request.ParentId.Value, ct)
                .ConfigureAwait(false);

            if (parent is null)
            {
                return Result.Failure<CostCodeSummary>(Error.NotFound(
                    CoreErrorCodes.CostCodeNotFound, "Parent cost code not found."));
            }

            level = parent.Level + 1;
            if (level > CostCodeHierarchy.MaxLevel)
            {
                return Result.Failure<CostCodeSummary>(Error.Validation(
                    CoreErrorCodes.CostCodeLevelInvalid,
                    $"Cost code hierarchy cannot exceed {CostCodeHierarchy.MaxLevel} levels."));
            }

            // BR-COR-23: only leaves are postable, so a postable code takes no children.
            if (parent.IsPostable)
            {
                return Result.Failure<CostCodeSummary>(Error.Validation(
                    CoreErrorCodes.CostCodeIsPostable, "A postable cost code cannot have children."));
            }

            normalizedCode = ChildCode(parent, normalizedCode);

            if (request.IsPostable)
            {
                var ancestorCat = await FindAncestorCategoryAsync(parent.Id, ct).ConfigureAwait(false);
                if (ancestorCat is not null &&
                    !string.Equals(ancestorCat, request.Category?.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return Result.Failure<CostCodeSummary>(Error.Validation(
                        CoreErrorCodes.CostCodeCategoryInvalid,
                        $"Postable cost code category '{request.Category}' must match ancestor category '{ancestorCat}'."));
                }
            }
        }

        var duplicateExists = await db.CostCodes
            .AnyAsync(c => c.Code == normalizedCode, ct)
            .ConfigureAwait(false);
        if (duplicateExists)
        {
            return Result.Failure<CostCodeSummary>(Error.Conflict(
                CoreErrorCodes.CostCodeCodeDuplicate,
                $"Cost code '{normalizedCode}' already exists."));
        }

        if (request.DefaultUnitCode is not null)
        {
            var unitError = await ValidateUnitCodeAsync(request.DefaultUnitCode, ct).ConfigureAwait(false);
            if (unitError is not null)
            {
                return Result.Failure<CostCodeSummary>(unitError);
            }
        }

        var tenantId = tenantContext.Current;
        var costCodeId = Guid.CreateVersion7();

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        try
        {
            var now = clock.UtcNow.UtcDateTime;

            var costCode = CostCode.Create(
                id: costCodeId,
                tenantId: tenantId,
                code: normalizedCode,
                nameAr: request.NameAr,
                nameEn: request.NameEn,
                level: level,
                path: normalizedCode,
                sortOrder: request.SortOrder,
                isPostable: request.IsPostable,
                parentId: request.ParentId,
                category: request.Category,
                tradeId: request.TradeId,
                defaultUnitCode: request.DefaultUnitCode);

            costCode.CreatedAt = now;
            costCode.CreatedBy = actorId;
            costCode.UpdatedAt = now;
            costCode.UpdatedBy = actorId;

            await outbox.PublishAsync(
                    new CostCodeCreatedV1(
                        costCode.Id, costCode.Code, costCode.NameAr, costCode.Category,
                        costCode.TradeId, costCode.ParentId, costCode.IsPostable, costCode.Path),
                    actorId: actorId,
                    cancellationToken: ct)
                .ConfigureAwait(false);

            db.CostCodes.Add(costCode);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            var createdCode = costCode.Code;
            var createdPath = costCode.Path;
            var createdLevel = costCode.Level;
            var createdTenantId = tenantId.Value;

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Created cost code {CostCode} at path {Path} level {Level} for tenant {TenantId} by actor {ActorId}.",
                    createdCode,
                    createdPath,
                    createdLevel,
                    createdTenantId,
                    actorId);
            }

            CostCodeMetrics.CostCodesCreated.Add(
                1,
                new KeyValuePair<string, object?>("level", createdLevel));

            return Result.Success(ToSummary(costCode));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Rejected cost code {CostCode} for tenant {TenantId}: {ErrorCode}.",
                normalizedCode,
                tenantContext.Current.Value,
                ex.Code);
            return Result.Failure<CostCodeSummary>(Error.Validation(ex.Code, ex.Message));
        }
        catch (ArgumentException ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Rejected cost code {CostCode} for tenant {TenantId}: invalid argument.",
                normalizedCode,
                tenantContext.Current.Value);
            return Result.Failure<CostCodeSummary>(Error.Validation(
                CoreErrorCodes.CostCodeCodeRequired, ex.Message));
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Rejected cost code {CostCode} for tenant {TenantId}: code already exists.",
                normalizedCode,
                tenantContext.Current.Value);
            return Result.Failure<CostCodeSummary>(Error.Conflict(
                CoreErrorCodes.CostCodeCodeDuplicate,
                $"Cost code '{normalizedCode}' already exists."));
        }
    }

    public async Task<Result<CostCodeSummary>> UpdateAsync(
        Guid id,
        Guid actorId,
        UpdateCostCodeRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<CostCodeSummary>(Error.Validation(
                "core.cost_code_id_invalid", "Cost code ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<CostCodeSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        if (request.DefaultUnitCode is not null)
        {
            var unitError = await ValidateUnitCodeAsync(request.DefaultUnitCode, ct).ConfigureAwait(false);
            if (unitError is not null)
            {
                return Result.Failure<CostCodeSummary>(unitError);
            }
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        var costCode = await db.CostCodes
            .SingleOrDefaultAsync(c => c.Id == id, ct)
            .ConfigureAwait(false);

        if (costCode is null)
        {
            return Result.Failure<CostCodeSummary>(Error.NotFound(
                CoreErrorCodes.CostCodeNotFound, "Cost code not found."));
        }

        if (expectedRowVersion.HasValue && costCode.RowVersion != expectedRowVersion.Value)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<CostCodeSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({costCode.RowVersion}) does not match the supplied If-Match precondition."));
        }

        try
        {
            var before = (costCode.NameAr, costCode.NameEn, costCode.SortOrder, costCode.Category, costCode.DefaultUnitCode);

            if (costCode.IsPostable && request.Category is not null && costCode.ParentId is { } pid)
            {
                var ancestorCat = await FindAncestorCategoryAsync(pid, ct).ConfigureAwait(false);
                if (ancestorCat is not null &&
                    !string.Equals(ancestorCat, request.Category.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    await transaction.RollbackAsync(ct).ConfigureAwait(false);
                    return Result.Failure<CostCodeSummary>(Error.Validation(
                        CoreErrorCodes.CostCodeCategoryInvalid,
                        $"Postable cost code category '{request.Category}' must match ancestor category '{ancestorCat}'."));
                }
            }

            costCode.UpdateDetails(
                request.NameAr,
                request.NameEn,
                request.SortOrder,
                request.Category,
                request.DefaultUnitCode);

            costCode.UpdatedAt = clock.UtcNow.UtcDateTime;
            costCode.UpdatedBy = actorId;

            var changed = new List<string>();
            if (before.NameAr != costCode.NameAr) changed.Add("nameAr");
            if (before.NameEn != costCode.NameEn) changed.Add("nameEn");
            if (before.SortOrder != costCode.SortOrder) changed.Add("sortOrder");
            if (before.Category != costCode.Category) changed.Add("category");
            if (before.DefaultUnitCode != costCode.DefaultUnitCode) changed.Add("defaultUnitCode");
            if (changed.Count > 0)
            {
                await PublishUpdated(costCode, [.. changed], actorId, ct).ConfigureAwait(false);
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            var updatedCode = costCode.Code;
            var updatedTenantId = tenantContext.Current.Value;

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Updated cost code {CostCode} for tenant {TenantId} by actor {ActorId}.",
                    updatedCode,
                    updatedTenantId,
                    actorId);
            }

            return Result.Success(ToSummary(costCode));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Concurrent modification rejected for cost code {CostCodeId} in tenant {TenantId}.",
                id,
                tenantContext.Current.Value);
            return Result.Failure<CostCodeSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource was modified concurrently. Refresh and retry with the latest ETag."));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Rejected cost code update {CostCodeId} in tenant {TenantId}: {ErrorCode}.",
                id,
                tenantContext.Current.Value,
                ex.Code);
            return Result.Failure<CostCodeSummary>(Error.Validation(ex.Code, ex.Message));
        }
    }

    public Task<Result<CostCodeSummary>> DeactivateAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default) =>
        SetActiveAsync(id, isActive: false, expectedRowVersion, ct);

    public Task<Result<CostCodeSummary>> ReactivateAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default) =>
        SetActiveAsync(id, isActive: true, expectedRowVersion, ct);

    private async Task<Result<CostCodeSummary>> SetActiveAsync(
        Guid id,
        bool isActive,
        uint? expectedRowVersion,
        CancellationToken ct)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<CostCodeSummary>(Error.Validation(
                "core.cost_code_id_invalid", "Cost code ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<CostCodeSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        if (!isActive)
        {
            var hasActiveChildren = await db.CostCodes
                .AnyAsync(c => c.ParentId == id && c.IsActive, ct)
                .ConfigureAwait(false);
            if (hasActiveChildren)
            {
                return Result.Failure<CostCodeSummary>(Error.Validation(
                    CoreErrorCodes.CostCodeHasActiveChildren,
                    "Cannot deactivate a cost code that has active child codes."));
            }
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        var costCode = await db.CostCodes
            .SingleOrDefaultAsync(c => c.Id == id, ct)
            .ConfigureAwait(false);

        if (costCode is null)
        {
            return Result.Failure<CostCodeSummary>(Error.NotFound(
                CoreErrorCodes.CostCodeNotFound, "Cost code not found."));
        }

        if (expectedRowVersion.HasValue && costCode.RowVersion != expectedRowVersion.Value)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<CostCodeSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({costCode.RowVersion}) does not match the supplied If-Match precondition."));
        }

        try
        {
            if (isActive)
            {
                costCode.Restore();
            }
            else
            {
                costCode.Retire();
            }

            costCode.UpdatedAt = clock.UtcNow.UtcDateTime;
            await PublishUpdated(costCode, ["isActive"], null, ct).ConfigureAwait(false);

            // BR-COR-31: planned work packages lose the link; active ones keep it and are flagged.
            var usedByActive = false;
            if (!isActive)
            {
                var links = await db.WorkPackageCostCodes
                    .Where(l => l.CostCodeId == id)
                    .Join(db.WorkPackages, l => l.WorkPackageId, w => w.Id, (l, w) => new { Link = l, w.Status })
                    .ToListAsync(ct)
                    .ConfigureAwait(false);
                db.WorkPackageCostCodes.RemoveRange(
                    links.Where(x => x.Status == WorkPackageStatus.Planned).Select(x => x.Link));
                usedByActive = links.Any(x => x.Status == WorkPackageStatus.Active);
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            var activeCode = costCode.Code;
            var activeTenantId = tenantContext.Current.Value;

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Cost code {CostCode} in tenant {TenantId} set to active={IsActive}.",
                    activeCode,
                    activeTenantId,
                    isActive);
            }

            CostCodeMetrics.CostCodeActiveStateChanges.Add(
                1,
                new KeyValuePair<string, object?>("is_active", isActive));

            var summary = ToSummary(costCode);
            return Result.Success(usedByActive
                ? summary with { Warnings = ["core.cost_code_used_by_active_work_packages"] }
                : summary);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Concurrent modification rejected for cost code {CostCodeId} in tenant {TenantId}.",
                id,
                tenantContext.Current.Value);
            return Result.Failure<CostCodeSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource was modified concurrently. Refresh and retry with the latest ETag."));
        }
    }

    private async Task<string?> FindAncestorCategoryAsync(Guid? startParentId, CancellationToken ct)
    {
        var currentId = startParentId;
        for (var hop = 0; hop < CostCodeHierarchy.MaxLevel && currentId is { } id; hop++)
        {
            var node = await db.CostCodes
                .AsNoTracking()
                .Where(c => c.Id == id)
                .Select(c => new { c.Category, c.ParentId })
                .SingleOrDefaultAsync(ct)
                .ConfigureAwait(false);
            if (node is null) break;
            if (!string.IsNullOrWhiteSpace(node.Category)) return node.Category;
            currentId = node.ParentId;
        }

        return null;
    }

    private async Task<Error?> ValidateUnitCodeAsync(string unitCode, CancellationToken ct)
    {
        var normalized = unitCode.Trim().ToLowerInvariant();
        var exists = await db.Units
            .AnyAsync(u => u.Code == normalized && u.IsActive, ct)
            .ConfigureAwait(false);

        return exists
            ? null
            : Error.Validation(
                CoreErrorCodes.UnitNotFound,
                $"Unit '{unitCode}' does not exist or is inactive.");
    }

    private static CostCodeSummary ToSummary(CostCode costCode) => new(
        Id: costCode.Id,
        Code: costCode.Code,
        ParentId: costCode.ParentId,
        Level: costCode.Level,
        Path: costCode.Path,
        NameAr: costCode.NameAr,
        NameEn: costCode.NameEn,
        TradeId: costCode.TradeId,
        Category: costCode.Category,
        IsPostable: costCode.IsPostable,
        DefaultUnitCode: costCode.DefaultUnitCode,
        IsActive: costCode.IsActive,
        SortOrder: costCode.SortOrder,
        RowVersion: costCode.RowVersion);
}
