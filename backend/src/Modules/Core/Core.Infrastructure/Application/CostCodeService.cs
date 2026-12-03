using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Infrastructure.Persistence;
using Construction.Core.Infrastructure.Telemetry;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Construction.Core.Infrastructure.Application;

internal sealed class CostCodeService(
    CoreDbContext db,
    IClock clock,
    ITenantContext tenantContext,
    ILogger<CostCodeService> logger) : ICostCodeService
{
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

        var duplicateExists = await db.CostCodes
            .AnyAsync(c => c.Code == normalizedCode, ct)
            .ConfigureAwait(false);
        if (duplicateExists)
        {
            return Result.Failure<CostCodeSummary>(Error.Conflict(
                CoreErrorCodes.CostCodeCodeDuplicate,
                $"Cost code '{normalizedCode}' already exists."));
        }

        CostCode? parent = null;
        var level = CostCodeHierarchy.MinLevel;
        var path = normalizedCode;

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

            path = $"{parent.Path}{CostCodeHierarchy.PathSeparator}{normalizedCode}";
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
                path: path,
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

            // A code that gains its first child becomes a grouping node.
            if (parent is not null && parent.IsPostable)
            {
                parent.ClearPostable();
                parent.UpdatedAt = now;
                parent.UpdatedBy = actorId;
            }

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
            costCode.UpdateDetails(
                request.NameAr,
                request.NameEn,
                request.SortOrder,
                request.Category,
                request.DefaultUnitCode);

            costCode.UpdatedAt = clock.UtcNow.UtcDateTime;
            costCode.UpdatedBy = actorId;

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
