using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Settings;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Application;

internal sealed class CompanySettingsService(CoreDbContext db, ITenantContext tenantContext) : ICompanySettingsService
{
    public async Task<CompanySettingsDto> GetAsync(CancellationToken ct = default)
    {
        var settings = await EnsureSettingsAsync(ct).ConfigureAwait(false);
        var hasProjects = await db.Projects.AsNoTracking().AnyAsync(ct).ConfigureAwait(false);
        return ToDto(settings, hasProjects);
    }

    public async Task<Result<CompanySettingsDto>> UpdateAsync(
        UpdateCompanySettingsRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var settings = await EnsureSettingsAsync(ct).ConfigureAwait(false);
        if (expectedRowVersion.HasValue && settings.RowVersion != expectedRowVersion.Value)
        {
            return Result.Failure<CompanySettingsDto>(
                Error.PreconditionFailed("concurrency.precondition_failed",
                    $"The resource current version ({settings.RowVersion}) does not match the supplied If-Match precondition."));
        }

        var hasProjects = await db.Projects.AsNoTracking().AnyAsync(ct).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(request.BaseCurrency))
        {
            var requestedBase = request.BaseCurrency.Trim().ToUpperInvariant();
            if (!string.Equals(requestedBase, settings.BaseCurrency, StringComparison.Ordinal) && hasProjects)
            {
                return Result.Failure<CompanySettingsDto>(
                    Error.Conflict(CoreErrorCodes.BaseCurrencyLocked, "Base currency cannot change once a project exists."));
            }
        }

        if (request.FiscalYearStartMonth is < 1 or > 12)
        {
            return Result.Failure<CompanySettingsDto>(
                Error.Validation(CoreErrorCodes.FiscalStartInvalid, "Fiscal year start month must be between 1 and 12."));
        }

        if (request.DefaultVatTaxCodeId.HasValue)
        {
            var taxCode = await db.TaxCodes
                .AsNoTracking()
                .SingleOrDefaultAsync(t => t.Id == request.DefaultVatTaxCodeId.Value, ct)
                .ConfigureAwait(false);

            if (taxCode is null || !taxCode.IsActive || taxCode.TaxType != "vat")
            {
                return Result.Failure<CompanySettingsDto>(
                    Error.Validation(CoreErrorCodes.DefaultVatTaxCodeInvalid, "Default VAT tax code must be an active VAT code."));
            }
        }

        settings.UpdateIdentity(
            request.LegalNameAr,
            request.LegalNameEn,
            request.TradeName,
            request.CommercialRegisterNo,
            request.TaxRegistrationNo,
            request.TaxOffice,
            request.AddressAr,
            request.AddressEn,
            request.City,
            request.Governorate,
            request.CountryCode,
            request.Phone,
            request.Email,
            request.Website,
            request.LogoFileId);

        settings.UpdateDefaults(
            request.BaseCurrency,
            request.DefaultTimezone,
            request.DefaultLanguage,
            request.NumeralSystem,
            request.CalendarDisplay,
            request.FiscalYearStartMonth,
            request.WeekendDays,
            request.DefaultVatTaxCodeId,
            request.DefaultPaymentTermsDays,
            request.PartyReviewRequired,
            request.MaterialReviewRequired,
            request.FxMaxAgeDays,
            request.ScheduleRequiredForGoLive,
            request.OnboardingCompletedAt);

        await EnsureCurrencyExistsAsync(settings.BaseCurrency, ct).ConfigureAwait(false);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(ToDto(settings, hasProjects));
    }

    public async Task<IReadOnlyList<CurrencyDto>> ListCurrenciesAsync(CancellationToken ct = default)
    {
        var settings = await EnsureSettingsAsync(ct).ConfigureAwait(false);
        var items = await db.Currencies
            .AsNoTracking()
            .OrderBy(c => c.Code)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return items.Select(c => new CurrencyDto(
            c.Id,
            c.Code,
            c.NameAr,
            c.NameEn,
            c.Symbol,
            c.Decimals,
            c.IsEnabled,
            string.Equals(c.Code, settings.BaseCurrency, StringComparison.Ordinal))).ToArray();
    }

    public async Task<Result<CurrencyDto>> UpsertCurrencyAsync(UpsertCurrencyRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return Result.Failure<CurrencyDto>(Error.Validation(CoreErrorCodes.CurrencyUnknown, "Currency code is required."));
        }

        var settings = await EnsureSettingsAsync(ct).ConfigureAwait(false);
        var normCode = request.Code.Trim().ToUpperInvariant();
        var isBase = string.Equals(normCode, settings.BaseCurrency, StringComparison.Ordinal);

        if (isBase && !request.IsEnabled)
        {
            return Result.Failure<CurrencyDto>(
                Error.Conflict(CoreErrorCodes.BaseCurrencyCannotDisable, "The base currency cannot be disabled."));
        }

        var existing = await db.Currencies
            .SingleOrDefaultAsync(c => c.Code == normCode, ct)
            .ConfigureAwait(false);

        if (existing is null)
        {
            existing = Currency.Create(
                Guid.CreateVersion7(),
                tenantContext.Current,
                normCode,
                request.NameAr,
                request.NameEn,
                request.Symbol,
                request.Decimals,
                request.IsEnabled);
            db.Currencies.Add(existing);
        }
        else
        {
            existing.Update(request.NameAr, request.NameEn, request.Symbol, request.Decimals, request.IsEnabled);
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(new CurrencyDto(
            existing.Id, existing.Code, existing.NameAr, existing.NameEn, existing.Symbol, existing.Decimals, existing.IsEnabled, isBase));
    }

    public async Task<Result<CurrencyDto>> ToggleCurrencyAsync(string code, bool isEnabled, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return Result.Failure<CurrencyDto>(Error.NotFound(CoreErrorCodes.CurrencyUnknown, "Currency not found."));
        }

        var settings = await EnsureSettingsAsync(ct).ConfigureAwait(false);
        var normCode = code.Trim().ToUpperInvariant();
        var isBase = string.Equals(normCode, settings.BaseCurrency, StringComparison.Ordinal);

        if (isBase && !isEnabled)
        {
            return Result.Failure<CurrencyDto>(
                Error.Conflict(CoreErrorCodes.BaseCurrencyCannotDisable, "The base currency cannot be disabled."));
        }

        var currency = await db.Currencies
            .SingleOrDefaultAsync(c => c.Code == normCode, ct)
            .ConfigureAwait(false);

        if (currency is null)
        {
            return Result.Failure<CurrencyDto>(Error.NotFound(CoreErrorCodes.CurrencyUnknown, $"Currency '{normCode}' not found."));
        }

        currency.SetEnabled(isEnabled);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return Result.Success(new CurrencyDto(
            currency.Id, currency.Code, currency.NameAr, currency.NameEn, currency.Symbol, currency.Decimals, currency.IsEnabled, isBase));
    }

    private async Task<CompanySettings> EnsureSettingsAsync(CancellationToken ct)
    {
        var settings = await db.CompanySettings.SingleOrDefaultAsync(ct).ConfigureAwait(false);
        if (settings is null)
        {
            settings = CompanySettings.CreateDefault(Guid.CreateVersion7(), tenantContext.Current);
            db.CompanySettings.Add(settings);
            await EnsureCurrencyExistsAsync(settings.BaseCurrency, ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        return settings;
    }

    private async Task EnsureCurrencyExistsAsync(string code, CancellationToken ct)
    {
        var exists = await db.Currencies.AnyAsync(c => c.Code == code, ct).ConfigureAwait(false);
        if (!exists)
        {
            var (nameAr, nameEn, symbol) = code switch
            {
                "EGP" => ("جنيه مصري", "Egyptian Pound", "ج.م"),
                "USD" => ("دولار أمريكي", "US Dollar", "$"),
                "SAR" => ("ريال سعودي", "Saudi Riyal", "ر.س"),
                "EUR" => ("يورو", "Euro", "€"),
                _ => (code, code, code)
            };

            db.Currencies.Add(Currency.Create(
                Guid.CreateVersion7(), tenantContext.Current, code, nameAr, nameEn, symbol, 2, isEnabled: true));
        }
    }

    private static CompanySettingsDto ToDto(CompanySettings s, bool hasProjects) => new(
        s.Id,
        s.LegalNameAr,
        s.LegalNameEn,
        s.TradeName,
        s.CommercialRegisterNo,
        s.TaxRegistrationNo,
        s.TaxOffice,
        s.AddressAr,
        s.AddressEn,
        s.City,
        s.Governorate,
        s.CountryCode,
        s.Phone,
        s.Email,
        s.Website,
        s.LogoFileId,
        s.BaseCurrency,
        hasProjects,
        s.DefaultTimezone,
        s.DefaultLanguage,
        s.NumeralSystem,
        s.CalendarDisplay,
        s.FiscalYearStartMonth,
        s.WeekendDays,
        s.DefaultVatTaxCodeId,
        s.DefaultPaymentTermsDays,
        s.PartyReviewRequired,
        s.MaterialReviewRequired,
        s.FxMaxAgeDays,
        s.ScheduleRequiredForGoLive,
        s.SeedVersion,
        s.OnboardingCompletedAt,
        s.RowVersion);
}
