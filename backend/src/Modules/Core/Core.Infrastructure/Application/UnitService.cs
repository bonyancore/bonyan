using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Infrastructure.Persistence;
using Construction.Core.Infrastructure.Telemetry;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Construction.Core.Infrastructure.Application;

internal sealed class UnitService(
    CoreDbContext db,
    IClock clock,
    ITenantContext tenantContext,
    ILogger<UnitService> logger) : IUnitService
{
    public async Task<Result<IReadOnlyList<UnitSummary>>> ListAsync(
        string? dimension = null,
        bool? isActive = null,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<UnitSummary>>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        if (!string.IsNullOrWhiteSpace(dimension))
        {
            var normalized = UnitDimensions.Normalize(dimension);
            if (!UnitDimensions.IsValid(normalized))
            {
                return Result.Failure<IReadOnlyList<UnitSummary>>(Error.Validation(
                    CoreErrorCodes.UnitDimensionInvalid, $"Unknown unit dimension '{dimension}'."));
            }

            dimension = normalized;
        }

        var query = db.Units.AsNoTracking();

        if (dimension is not null)
        {
            query = query.Where(u => u.Dimension == dimension);
        }

        if (isActive.HasValue)
        {
            query = query.Where(u => u.IsActive == isActive.Value);
        }

        var units = await query
            .OrderBy(u => u.Dimension)
            .ThenBy(u => u.SortOrder)
            .ThenBy(u => u.Code)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<UnitSummary>>(units.Select(ToSummary).ToArray());
    }

    public async Task<Result<UnitSummary>> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<UnitSummary>(Error.Validation(
                "core.unit_id_invalid", "Unit ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<UnitSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var unit = await db.Units
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == id, ct)
            .ConfigureAwait(false);

        return unit is null
            ? Result.Failure<UnitSummary>(Error.NotFound(
                CoreErrorCodes.UnitNotFound, "Unit not found."))
            : Result.Success(ToSummary(unit));
    }

    public async Task<Result<UnitSummary>> CreateAsync(
        Guid actorId,
        CreateUnitRequest request,
        CancellationToken ct = default)
    {
        if (actorId == Guid.Empty)
        {
            return Result.Failure<UnitSummary>(Error.Validation(
                "core.actor_id_invalid", "Actor ID cannot be empty."));
        }

        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return Result.Failure<UnitSummary>(Error.Validation(
                CoreErrorCodes.UnitCodeRequired, "Unit code is required."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<UnitSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var normalizedCode = request.Code.Trim().ToLowerInvariant();

        var duplicateExists = await db.Units
            .AnyAsync(u => u.Code == normalizedCode, ct)
            .ConfigureAwait(false);
        if (duplicateExists)
        {
            return Result.Failure<UnitSummary>(Error.Conflict(
                CoreErrorCodes.UnitCodeDuplicate, $"Unit code '{normalizedCode}' already exists."));
        }

        var baseUnitCode = string.IsNullOrWhiteSpace(request.BaseUnitCode)
            ? null
            : request.BaseUnitCode.Trim().ToLowerInvariant();

        if (baseUnitCode is not null)
        {
            var baseUnitError = await ValidateBaseUnitAsync(normalizedCode, baseUnitCode, request.Dimension, ct)
                .ConfigureAwait(false);
            if (baseUnitError is not null)
            {
                return Result.Failure<UnitSummary>(baseUnitError);
            }
        }

        var tenantId = tenantContext.Current;
        var unitId = Guid.CreateVersion7();

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        try
        {
            var unit = Unit.Create(
                id: unitId,
                tenantId: tenantId,
                code: normalizedCode,
                nameAr: request.NameAr,
                nameEn: request.NameEn,
                dimension: request.Dimension,
                sortOrder: request.SortOrder,
                quantityDecimals: request.QuantityDecimals,
                baseUnitCode: baseUnitCode,
                toBaseFactor: request.ToBaseFactor,
                symbolAr: request.SymbolAr,
                symbolEn: request.SymbolEn);

            var now = clock.UtcNow.UtcDateTime;
            unit.CreatedAt = now;
            unit.CreatedBy = actorId;
            unit.UpdatedAt = now;
            unit.UpdatedBy = actorId;

            db.Units.Add(unit);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            var createdUnitCode = unit.Code;
            var createdDimension = unit.Dimension;
            var createdTenantId = tenantId.Value;

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Created unit {UnitCode} in dimension {Dimension} for tenant {TenantId} by actor {ActorId}.",
                    createdUnitCode,
                    createdDimension,
                    createdTenantId,
                    actorId);
            }

            CoreMetrics.UnitsCreated.Add(1, new KeyValuePair<string, object?>("dimension", createdDimension));

            return Result.Success(ToSummary(unit));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Rejected unit {UnitCode} for tenant {TenantId}: {ErrorCode}.",
                normalizedCode,
                tenantContext.Current.Value,
                ex.Code);
            return Result.Failure<UnitSummary>(Error.Validation(ex.Code, ex.Message));
        }
        catch (ArgumentException ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Rejected unit {UnitCode} for tenant {TenantId}: invalid argument.",
                normalizedCode,
                tenantContext.Current.Value);
            return Result.Failure<UnitSummary>(Error.Validation(
                CoreErrorCodes.UnitCodeRequired, ex.Message));
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Rejected unit {UnitCode} for tenant {TenantId}: code already exists.",
                normalizedCode,
                tenantContext.Current.Value);
            return Result.Failure<UnitSummary>(Error.Conflict(
                CoreErrorCodes.UnitCodeDuplicate, $"Unit code '{normalizedCode}' already exists."));
        }
    }

    public async Task<Result<UnitSummary>> UpdateAsync(
        Guid id,
        Guid actorId,
        UpdateUnitRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<UnitSummary>(Error.Validation(
                "core.unit_id_invalid", "Unit ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<UnitSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        var unit = await db.Units
            .SingleOrDefaultAsync(u => u.Id == id, ct)
            .ConfigureAwait(false);

        if (unit is null)
        {
            return Result.Failure<UnitSummary>(Error.NotFound(
                CoreErrorCodes.UnitNotFound, "Unit not found."));
        }

        if (expectedRowVersion.HasValue && unit.RowVersion != expectedRowVersion.Value)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<UnitSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({unit.RowVersion}) does not match the supplied If-Match precondition."));
        }

        try
        {
            unit.UpdateDetails(request.NameAr, request.NameEn, request.SymbolAr, request.SymbolEn, request.SortOrder);
            unit.UpdatedAt = clock.UtcNow.UtcDateTime;
            unit.UpdatedBy = actorId;

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            var updatedUnitCode = unit.Code;
            var updatedTenantId = tenantContext.Current.Value;

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Updated unit {UnitCode} for tenant {TenantId} by actor {ActorId}.",
                    updatedUnitCode,
                    updatedTenantId,
                    actorId);
            }

            return Result.Success(ToSummary(unit));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Concurrent modification rejected for unit {UnitId} in tenant {TenantId}.",
                id,
                tenantContext.Current.Value);
            return Result.Failure<UnitSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource was modified concurrently. Refresh and retry with the latest ETag."));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<UnitSummary>(Error.Validation(ex.Code, ex.Message));
        }
    }

    public Task<Result<UnitSummary>> DeactivateAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default) =>
        SetActiveAsync(id, isActive: false, expectedRowVersion, ct);

    public Task<Result<UnitSummary>> ReactivateAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default) =>
        SetActiveAsync(id, isActive: true, expectedRowVersion, ct);

    public async Task<Result<IReadOnlyList<UnitConversionSummary>>> ListConversionsAsync(
        string? fromUnitCode = null,
        string? toUnitCode = null,
        Guid? materialId = null,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<IReadOnlyList<UnitConversionSummary>>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var query = db.UnitConversions.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(fromUnitCode))
        {
            var normalized = fromUnitCode.Trim().ToLowerInvariant();
            query = query.Where(c => c.FromUnitCode == normalized);
        }

        if (!string.IsNullOrWhiteSpace(toUnitCode))
        {
            var normalized = toUnitCode.Trim().ToLowerInvariant();
            query = query.Where(c => c.ToUnitCode == normalized);
        }

        if (materialId.HasValue)
        {
            query = query.Where(c => c.MaterialId == materialId.Value);
        }

        var conversions = await query
            .OrderBy(c => c.FromUnitCode)
            .ThenBy(c => c.ToUnitCode)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return Result.Success<IReadOnlyList<UnitConversionSummary>>(
            conversions.Select(ToSummary).ToArray());
    }

    public async Task<Result<UnitConversionSummary>> AddConversionAsync(
        Guid actorId,
        CreateUnitConversionRequest request,
        CancellationToken ct = default)
    {
        if (actorId == Guid.Empty)
        {
            return Result.Failure<UnitConversionSummary>(Error.Validation(
                "core.actor_id_invalid", "Actor ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<UnitConversionSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        if (string.IsNullOrWhiteSpace(request.FromUnitCode) || string.IsNullOrWhiteSpace(request.ToUnitCode))
        {
            return Result.Failure<UnitConversionSummary>(Error.Validation(
                CoreErrorCodes.UnitCodeRequired, "Both unit codes are required."));
        }

        var fromCode = request.FromUnitCode.Trim().ToLowerInvariant();
        var toCode = request.ToUnitCode.Trim().ToLowerInvariant();

        if (string.Equals(fromCode, toCode, StringComparison.Ordinal))
        {
            return Result.Failure<UnitConversionSummary>(Error.Validation(
                CoreErrorCodes.UnitConversionSameUnit, "A conversion must relate two different units."));
        }

        var knownCodes = await db.Units
            .Where(u => u.Code == fromCode || u.Code == toCode)
            .Select(u => u.Code)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (!knownCodes.Contains(fromCode, StringComparer.Ordinal))
        {
            return Result.Failure<UnitConversionSummary>(Error.Validation(
                CoreErrorCodes.UnitNotFound, $"Unit '{fromCode}' does not exist."));
        }

        if (!knownCodes.Contains(toCode, StringComparer.Ordinal))
        {
            return Result.Failure<UnitConversionSummary>(Error.Validation(
                CoreErrorCodes.UnitNotFound, $"Unit '{toCode}' does not exist."));
        }

        var duplicateExists = await db.UnitConversions
            .AnyAsync(
                c => c.FromUnitCode == fromCode &&
                     c.ToUnitCode == toCode &&
                     c.MaterialId == request.MaterialId,
                ct)
            .ConfigureAwait(false);
        if (duplicateExists)
        {
            return Result.Failure<UnitConversionSummary>(Error.Conflict(
                CoreErrorCodes.UnitConversionDuplicate,
                $"A conversion from '{fromCode}' to '{toCode}' already exists for this material scope."));
        }

        var tenantId = tenantContext.Current;
        var conversionId = Guid.CreateVersion7();

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        try
        {
            var conversion = UnitConversion.Create(
                id: conversionId,
                tenantId: tenantId,
                fromUnitCode: fromCode,
                toUnitCode: toCode,
                factor: request.Factor,
                kind: request.Kind,
                materialId: request.MaterialId,
                note: request.Note);

            var now = clock.UtcNow.UtcDateTime;
            conversion.CreatedAt = now;
            conversion.CreatedBy = actorId;
            conversion.UpdatedAt = now;
            conversion.UpdatedBy = actorId;

            db.UnitConversions.Add(conversion);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            var conversionKind = conversion.Kind;
            var conversionTenantId = tenantId.Value;

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Added conversion {FromUnit}->{ToUnit} factor {Factor} in tenant {TenantId} by actor {ActorId}.",
                    fromCode,
                    toCode,
                    conversion.Factor,
                    conversionTenantId,
                    actorId);
            }

            CoreMetrics.UnitConversionsAdded.Add(
                1,
                new KeyValuePair<string, object?>("kind", conversionKind));

            return Result.Success(ToSummary(conversion));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Rejected conversion {FromUnit}->{ToUnit} in tenant {TenantId}: {ErrorCode}.",
                fromCode,
                toCode,
                tenantContext.Current.Value,
                ex.Code);
            return Result.Failure<UnitConversionSummary>(Error.Validation(ex.Code, ex.Message));
        }
        catch (ArgumentException ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Rejected conversion {FromUnit}->{ToUnit} in tenant {TenantId}: invalid argument.",
                fromCode,
                toCode,
                tenantContext.Current.Value);
            return Result.Failure<UnitConversionSummary>(Error.Validation(
                CoreErrorCodes.UnitCodeRequired, ex.Message));
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Rejected conversion {FromUnit}->{ToUnit} in tenant {TenantId}: pair already exists.",
                fromCode,
                toCode,
                tenantContext.Current.Value);
            return Result.Failure<UnitConversionSummary>(Error.Conflict(
                CoreErrorCodes.UnitConversionDuplicate,
                $"A conversion from '{fromCode}' to '{toCode}' already exists for this material scope."));
        }
    }

    public async Task<Result<UnitConversionSummary>> UpdateConversionAsync(
        Guid id,
        Guid actorId,
        UpdateUnitConversionRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<UnitConversionSummary>(Error.Validation(
                "core.unit_conversion_id_invalid", "Conversion ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<UnitConversionSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var conversion = await db.UnitConversions
            .SingleOrDefaultAsync(c => c.Id == id, ct)
            .ConfigureAwait(false);

        if (conversion is null)
        {
            return Result.Failure<UnitConversionSummary>(Error.NotFound(
                CoreErrorCodes.UnitConversionNotFound, "Unit conversion not found."));
        }

        if (expectedRowVersion.HasValue && conversion.RowVersion != expectedRowVersion.Value)
        {
            return Result.Failure<UnitConversionSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({conversion.RowVersion}) does not match the supplied If-Match precondition."));
        }

        try
        {
            conversion.UpdateFactor(request.Factor, request.Note);
            conversion.UpdatedAt = clock.UtcNow.UtcDateTime;
            conversion.UpdatedBy = actorId == Guid.Empty ? null : actorId;
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DomainRuleViolation ex)
        {
            return Result.Failure<UnitConversionSummary>(Error.Validation(ex.Code, ex.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<UnitConversionSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The unit conversion was modified by another request. Reload and retry."));
        }

        return Result.Success(ToSummary(conversion));
    }

    public async Task<Result<bool>> DeleteConversionAsync(Guid id, CancellationToken ct = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<bool>(Error.Validation(
                "core.unit_conversion_id_invalid", "Conversion ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<bool>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var conversion = await db.UnitConversions
            .SingleOrDefaultAsync(c => c.Id == id, ct)
            .ConfigureAwait(false);

        if (conversion is null)
        {
            return Result.Failure<bool>(Error.NotFound(
                CoreErrorCodes.UnitConversionNotFound, "Unit conversion not found."));
        }

        db.UnitConversions.Remove(conversion);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        var deletedFromUnit = conversion.FromUnitCode;
        var deletedToUnit = conversion.ToUnitCode;
        var deletedTenantId = tenantContext.Current.Value;

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Deleted conversion {FromUnit}->{ToUnit} in tenant {TenantId}.",
                deletedFromUnit,
                deletedToUnit,
                deletedTenantId);
        }
        return Result.Success(true);
    }

    public async Task<Result<ConvertResult>> ConvertAsync(
        ConvertRequest request,
        CancellationToken ct = default)
    {
        if (!tenantContext.HasTenant)
        {
            return Result.Failure<ConvertResult>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        if (string.IsNullOrWhiteSpace(request.FromUnitCode) || string.IsNullOrWhiteSpace(request.ToUnitCode))
        {
            return Result.Failure<ConvertResult>(Error.Validation(
                CoreErrorCodes.UnitCodeRequired, "Both unit codes are required."));
        }

        var units = await db.Units.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);
        var conversions = await db.UnitConversions.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);

        var converter = new UnitConverter(units, conversions);
        var converted = converter.Convert(
            request.Qty,
            request.FromUnitCode,
            request.ToUnitCode,
            request.MaterialId);

        if (converted.IsFailure)
        {
            logger.LogWarning(
                "Conversion {FromUnit}->{ToUnit} failed in tenant {TenantId}: {ErrorCode}.",
                request.FromUnitCode,
                request.ToUnitCode,
                tenantContext.Current.Value,
                converted.Error.Code);

            CoreMetrics.UnitConversionsFailed.Add(
                1,
                new KeyValuePair<string, object?>("error_code", converted.Error.Code));
        }

        return converted.IsSuccess
            ? Result.Success(new ConvertResult(
                converted.Value,
                request.FromUnitCode.Trim().ToLowerInvariant(),
                request.ToUnitCode.Trim().ToLowerInvariant()))
            : Result.Failure<ConvertResult>(converted.Error);
    }

    private async Task<Result<UnitSummary>> SetActiveAsync(
        Guid id,
        bool isActive,
        uint? expectedRowVersion,
        CancellationToken ct)
    {
        if (id == Guid.Empty)
        {
            return Result.Failure<UnitSummary>(Error.Validation(
                "core.unit_id_invalid", "Unit ID cannot be empty."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<UnitSummary>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct)
            .ConfigureAwait(false);

        var unit = await db.Units
            .SingleOrDefaultAsync(u => u.Id == id, ct)
            .ConfigureAwait(false);

        if (unit is null)
        {
            return Result.Failure<UnitSummary>(Error.NotFound(
                CoreErrorCodes.UnitNotFound, "Unit not found."));
        }

        if (expectedRowVersion.HasValue && unit.RowVersion != expectedRowVersion.Value)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<UnitSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                $"The resource current version ({unit.RowVersion}) does not match the supplied If-Match precondition."));
        }

        try
        {
            if (isActive)
            {
                unit.Restore();
            }
            else
            {
                // A unit still referenced by a work package cannot be retired.
                var inUse = await db.WorkPackages.AnyAsync(w => w.DefaultUnitCode == unit.Code, ct)
                    .ConfigureAwait(false);

                if (inUse)
                {
                    await transaction.RollbackAsync(ct).ConfigureAwait(false);
                    logger.LogWarning(
                        "Refused to retire unit {UnitCode} in tenant {TenantId}: still used by a work package.",
                        unit.Code,
                        tenantContext.Current.Value);
                    CoreMetrics.UnitRetireRefusedInUse.Add(1);
                    return Result.Failure<UnitSummary>(Error.Conflict(
                        CoreErrorCodes.UnitInUse,
                        $"Unit '{unit.Code}' is still used by a work package."));
                }

                unit.Retire();
            }

            unit.UpdatedAt = clock.UtcNow.UtcDateTime;

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            var activeUnitCode = unit.Code;
            var activeTenantId = tenantContext.Current.Value;

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Unit {UnitCode} in tenant {TenantId} set to active={IsActive}.",
                    activeUnitCode,
                    activeTenantId,
                    isActive);
            }

            CoreMetrics.UnitActiveStateChanges.Add(
                1,
                new KeyValuePair<string, object?>("is_active", isActive));

            return Result.Success(ToSummary(unit));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            logger.LogWarning(
                "Concurrent modification rejected for unit {UnitId} in tenant {TenantId}.",
                id,
                tenantContext.Current.Value);
            return Result.Failure<UnitSummary>(Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource was modified concurrently. Refresh and retry with the latest ETag."));
        }
        catch (DomainRuleViolation ex)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<UnitSummary>(Error.Validation(ex.Code, ex.Message));
        }
    }

    private async Task<Error?> ValidateBaseUnitAsync(
        string unitCode,
        string baseUnitCode,
        string dimension,
        CancellationToken ct)
    {
        if (string.Equals(unitCode, baseUnitCode, StringComparison.Ordinal))
        {
            return Error.Validation(
                CoreErrorCodes.UnitBaseUnitInvalid, "A unit cannot be its own base unit.");
        }

        var baseUnit = await db.Units
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Code == baseUnitCode, ct)
            .ConfigureAwait(false);

        if (baseUnit is null)
        {
            return Error.Validation(
                CoreErrorCodes.UnitBaseUnitInvalid, $"Base unit '{baseUnitCode}' does not exist.");
        }

        if (!string.Equals(baseUnit.Dimension, UnitDimensions.Normalize(dimension), StringComparison.Ordinal))
        {
            return Error.Validation(
                CoreErrorCodes.UnitBaseUnitInvalid,
                $"Base unit '{baseUnitCode}' is in dimension '{baseUnit.Dimension}', not '{dimension}'.");
        }

        // A base unit is a root: it cannot itself point at another base unit.
        if (baseUnit.BaseUnitCode is not null)
        {
            return Error.Validation(
                CoreErrorCodes.UnitBaseUnitInvalid,
                $"Unit '{baseUnitCode}' is not a base unit; it already converts to '{baseUnit.BaseUnitCode}'.");
        }

        return null;
    }

    private static UnitSummary ToSummary(Unit unit) => new(
        Id: unit.Id,
        Code: unit.Code,
        NameAr: unit.NameAr,
        NameEn: unit.NameEn,
        SymbolAr: unit.SymbolAr,
        SymbolEn: unit.SymbolEn,
        Dimension: unit.Dimension,
        BaseUnitCode: unit.BaseUnitCode,
        ToBaseFactor: unit.ToBaseFactor,
        QuantityDecimals: unit.QuantityDecimals,
        IsSystem: unit.IsSystem,
        IsActive: unit.IsActive,
        SortOrder: unit.SortOrder,
        RowVersion: unit.RowVersion);

    private static UnitConversionSummary ToSummary(UnitConversion conversion) => new(
        Id: conversion.Id,
        FromUnitCode: conversion.FromUnitCode,
        ToUnitCode: conversion.ToUnitCode,
        Factor: conversion.Factor,
        Kind: conversion.Kind,
        MaterialId: conversion.MaterialId,
        Note: conversion.Note,
        RowVersion: conversion.RowVersion);
}
