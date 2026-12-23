using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Settings;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Application;

internal sealed class TaxCodeService(
    CoreDbContext db,
    ITenantContext tenantContext,
    ReferenceUsageChecker usageChecker) : ITaxCodeService, ITaxCodeProvider
{
    public async Task<IReadOnlyList<TaxCodeDto>> ListAsync(string? taxType = null, bool? isActive = null, CancellationToken ct = default)
    {
        var query = db.TaxCodes.Include(t => t.Rates).AsNoTracking();

        if (!string.IsNullOrWhiteSpace(taxType))
        {
            var norm = taxType.Trim().ToLowerInvariant();
            query = query.Where(t => t.TaxType == norm);
        }

        if (isActive.HasValue)
        {
            query = query.Where(t => t.IsActive == isActive.Value);
        }

        var list = await query.OrderBy(t => t.Code).ToListAsync(ct).ConfigureAwait(false);
        return list.Select(ToDto).ToArray();
    }

    public async Task<Result<TaxCodeDto>> CreateAsync(CreateTaxCodeRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var normCode = request.Code.Trim().ToUpperInvariant();
        if (await db.TaxCodes.AnyAsync(t => t.Code == normCode, ct).ConfigureAwait(false))
        {
            return Result.Failure<TaxCodeDto>(
                Error.Conflict(CoreErrorCodes.TaxCodeDuplicate, $"Tax code '{normCode}' already exists."));
        }

        var entity = TaxCode.Create(
            Guid.CreateVersion7(),
            tenantContext.Current,
            normCode,
            request.NameAr,
            request.NameEn,
            request.TaxType,
            request.AppliesTo,
            request.IsRecoverable,
            request.IsDefault);

        if (entity.IsDefault)
        {
            await ClearDefaultAsync(entity.TaxType, entity.AppliesTo, excludeId: null, ct).ConfigureAwait(false);
        }

        if (request.InitialRatePercent.HasValue)
        {
            var effectiveFrom = request.EffectiveFrom ?? new DateOnly(2000, 1, 1);
            entity.TryAddRate(Guid.CreateVersion7(), request.InitialRatePercent.Value, effectiveFrom, out _);
        }

        db.TaxCodes.Add(entity);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return Result.Success(ToDto(entity));
    }

    public async Task<Result<TaxCodeDto>> UpdateAsync(Guid id, UpdateTaxCodeRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var entity = await db.TaxCodes
            .Include(t => t.Rates)
            .SingleOrDefaultAsync(t => t.Id == id, ct)
            .ConfigureAwait(false);

        if (entity is null)
        {
            return Result.Failure<TaxCodeDto>(Error.NotFound(CoreErrorCodes.TaxCodeNotFound, "Tax code not found."));
        }

        if (request.IsDefault == true && !entity.IsDefault)
        {
            await ClearDefaultAsync(entity.TaxType, entity.AppliesTo, excludeId: entity.Id, ct).ConfigureAwait(false);
        }

        entity.Update(request.NameAr, request.NameEn, request.IsRecoverable, request.IsDefault, request.IsActive);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return Result.Success(ToDto(entity));
    }

    public async Task<Result<TaxCodeDto>> AddRateAsync(Guid id, AddTaxCodeRateRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var entity = await db.TaxCodes
            .Include(t => t.Rates)
            .SingleOrDefaultAsync(t => t.Id == id, ct)
            .ConfigureAwait(false);

        if (entity is null)
        {
            return Result.Failure<TaxCodeDto>(Error.NotFound(CoreErrorCodes.TaxCodeNotFound, "Tax code not found."));
        }

        if (!entity.TryAddRate(Guid.CreateVersion7(), request.RatePercent, request.EffectiveFrom, out var added) || added is null)
        {
            return Result.Failure<TaxCodeDto>(
                Error.Conflict(CoreErrorCodes.TaxRateOverlap, "Tax rate effective date overlaps an existing range."));
        }

        db.TaxCodeRates.Add(added);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return Result.Success(ToDto(entity));
    }

    public async Task<Result<TaxRateResolutionDto>> ResolveAsync(string code, DateOnly onDate, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return Result.Failure<TaxRateResolutionDto>(Error.NotFound(CoreErrorCodes.TaxRateMissing, "Tax code is required."));
        }

        var normCode = code.Trim().ToUpperInvariant();
        var entity = await db.TaxCodes
            .Include(t => t.Rates)
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Code == normCode && t.IsActive, ct)
            .ConfigureAwait(false);

        if (entity is null)
        {
            return Result.Failure<TaxRateResolutionDto>(
                Error.NotFound(CoreErrorCodes.TaxRateMissing, $"Active tax code '{normCode}' was not found."));
        }

        var rate = entity.ResolveRate(onDate);
        if (rate is null)
        {
            return Result.Failure<TaxRateResolutionDto>(
                Error.NotFound(CoreErrorCodes.TaxRateMissing, $"No tax rate in force for '{normCode}' on {onDate:yyyy-MM-dd}."));
        }

        return Result.Success(new TaxRateResolutionDto(
            entity.Id,
            entity.Code,
            entity.TaxType,
            rate.RatePercent,
            rate.EffectiveFrom,
            rate.EffectiveTo,
            entity.IsRecoverable));
    }

    public async Task<Result<decimal>> ComputeTaxAsync(
        string taxCode,
        decimal baseAmount,
        string currencyCode,
        DateOnly onDate,
        CancellationToken ct = default)
    {
        var rateResult = await ResolveAsync(taxCode, onDate, ct).ConfigureAwait(false);
        if (rateResult.IsFailure)
        {
            return Result.Failure<decimal>(rateResult.Error);
        }

        var normCurrency = currencyCode?.Trim().ToUpperInvariant() ?? string.Empty;
        var decimals = await db.Currencies
            .AsNoTracking()
            .Where(c => c.Code == normCurrency)
            .Select(c => (int?)c.Decimals)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false) ?? 2;

        return Result.Success(TaxCode.ComputeTax(baseAmount, rateResult.Value.RatePercent, decimals));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.TaxCodes.SingleOrDefaultAsync(t => t.Id == id, ct).ConfigureAwait(false);
        if (entity is null)
        {
            return Result.Failure(Error.NotFound(CoreErrorCodes.TaxCodeNotFound, "Tax code not found."));
        }

        var usage = await usageChecker.CheckAsync("tax_code", id, ct).ConfigureAwait(false);
        if (usage.IsFailure)
        {
            return Result.Failure(usage.Error);
        }
        if (usage.Value.Sum(u => u.UsageCount) > 0)
        {
            return Result.Failure(Error.Conflict(CoreErrorCodes.TaxCodeInUse, "Tax code is in use and cannot be deleted."));
        }

        db.TaxCodes.Remove(entity);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success();
    }

    private async Task ClearDefaultAsync(string taxType, string appliesTo, Guid? excludeId, CancellationToken ct)
    {
        var others = await db.TaxCodes
            .Where(t => t.TaxType == taxType && t.AppliesTo == appliesTo && t.IsDefault && (excludeId == null || t.Id != excludeId))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        foreach (var other in others)
        {
            other.SetDefault(false);
        }
    }

    private static TaxCodeDto ToDto(TaxCode t) => new(
        t.Id,
        t.Code,
        t.NameAr,
        t.NameEn,
        t.TaxType,
        t.AppliesTo,
        t.IsRecoverable,
        t.IsDefault,
        t.IsActive,
        t.Rates.OrderBy(r => r.EffectiveFrom)
            .Select(r => new TaxCodeRateDto(r.Id, r.RatePercent, r.EffectiveFrom, r.EffectiveTo))
            .ToArray());
}
