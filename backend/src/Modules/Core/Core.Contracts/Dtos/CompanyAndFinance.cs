namespace Construction.Core.Contracts.Dtos;

public sealed record CompanySettingsDto(
    Guid Id,
    string LegalNameAr,
    string? LegalNameEn,
    string? TradeName,
    string? CommercialRegisterNo,
    string? TaxRegistrationNo,
    string? TaxOffice,
    string? AddressAr,
    string? AddressEn,
    string? City,
    string? Governorate,
    string CountryCode,
    string? Phone,
    string? Email,
    string? Website,
    Guid? LogoFileId,
    string BaseCurrency,
    bool BaseCurrencyLocked,
    string DefaultTimezone,
    string DefaultLanguage,
    string NumeralSystem,
    string CalendarDisplay,
    int FiscalYearStartMonth,
    int[] WeekendDays,
    Guid? DefaultVatTaxCodeId,
    int? DefaultPaymentTermsDays,
    bool PartyReviewRequired,
    bool MaterialReviewRequired,
    int FxMaxAgeDays,
    bool ScheduleRequiredForGoLive,
    string? SeedVersion,
    DateTimeOffset? OnboardingCompletedAt,
    uint RowVersion);

public sealed record UpdateCompanySettingsRequest(
    string? LegalNameAr = null,
    string? LegalNameEn = null,
    string? TradeName = null,
    string? CommercialRegisterNo = null,
    string? TaxRegistrationNo = null,
    string? TaxOffice = null,
    string? AddressAr = null,
    string? AddressEn = null,
    string? City = null,
    string? Governorate = null,
    string? CountryCode = null,
    string? Phone = null,
    string? Email = null,
    string? Website = null,
    Guid? LogoFileId = null,
    string? BaseCurrency = null,
    string? DefaultTimezone = null,
    string? DefaultLanguage = null,
    string? NumeralSystem = null,
    string? CalendarDisplay = null,
    int? FiscalYearStartMonth = null,
    int[]? WeekendDays = null,
    Guid? DefaultVatTaxCodeId = null,
    int? DefaultPaymentTermsDays = null,
    bool? PartyReviewRequired = null,
    bool? MaterialReviewRequired = null,
    int? FxMaxAgeDays = null,
    bool? ScheduleRequiredForGoLive = null,
    DateTimeOffset? OnboardingCompletedAt = null);

public sealed record CurrencyDto(
    Guid Id,
    string Code,
    string NameAr,
    string NameEn,
    string? Symbol,
    int Decimals,
    bool IsEnabled,
    bool IsBaseCurrency);

public sealed record UpsertCurrencyRequest(
    string Code,
    string NameAr,
    string NameEn,
    string? Symbol = null,
    int Decimals = 2,
    bool IsEnabled = true);

public sealed record ToggleCurrencyRequest(bool IsEnabled);

public sealed record TaxCodeRateDto(
    Guid Id,
    decimal RatePercent,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);

public sealed record TaxCodeDto(
    Guid Id,
    string Code,
    string NameAr,
    string NameEn,
    string TaxType,
    string AppliesTo,
    bool IsRecoverable,
    bool IsDefault,
    bool IsActive,
    IReadOnlyList<TaxCodeRateDto> Rates);

public sealed record CreateTaxCodeRequest(
    string Code,
    string NameAr,
    string NameEn,
    string TaxType,
    string AppliesTo,
    bool IsRecoverable = true,
    bool IsDefault = false,
    decimal? InitialRatePercent = null,
    DateOnly? EffectiveFrom = null);

public sealed record UpdateTaxCodeRequest(
    string? NameAr = null,
    string? NameEn = null,
    bool? IsRecoverable = null,
    bool? IsDefault = null,
    bool? IsActive = null);

public sealed record AddTaxCodeRateRequest(
    decimal RatePercent,
    DateOnly EffectiveFrom);

public sealed record TaxRateResolutionDto(
    Guid TaxCodeId,
    string Code,
    string TaxType,
    decimal RatePercent,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    bool IsRecoverable);

public sealed record FiscalPeriodDto(
    Guid Id,
    Guid FiscalYearId,
    int PeriodNo,
    DateOnly StartDate,
    DateOnly EndDate,
    string NameAr,
    string NameEn);

public sealed record FiscalYearDto(
    Guid Id,
    int YearLabel,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status,
    IReadOnlyList<FiscalPeriodDto> Periods);

public sealed record CreateFiscalYearRequest(
    int YearLabel,
    DateOnly StartDate,
    DateOnly EndDate,
    bool GeneratePeriods = true,
    bool IncludeAdjustmentPeriod = false);

public sealed record GenerateFiscalPeriodsRequest(bool IncludeAdjustmentPeriod = false);

public sealed record ExchangeRateDto(
    Guid Id,
    string FromCurrency,
    string ToCurrency,
    string RateType,
    decimal Rate,
    DateOnly RateDate,
    DateOnly? ValidToDate,
    string SourceKind,
    string? Reference,
    Guid? ProjectId);

public sealed record CreateExchangeRateRequest(
    string FromCurrency,
    string ToCurrency,
    string RateType,
    decimal Rate,
    DateOnly RateDate,
    DateOnly? ValidToDate = null,
    string SourceKind = "manual",
    string? Reference = null,
    Guid? ProjectId = null);

public sealed record ExchangeRateResolutionDto(
    string FromCurrency,
    string ToCurrency,
    string RateType,
    decimal Rate,
    DateOnly? RateDate,
    int AgeDays,
    bool IsStale,
    bool IsInverse,
    Guid? ProjectId);

public sealed record HolidayDto(
    Guid Id,
    string Scope,
    Guid? ProjectId,
    DateOnly HolidayDate,
    string Kind,
    string NameAr,
    string NameEn);

public sealed record CreateHolidayRequest(
    string Scope,
    DateOnly HolidayDate,
    string Kind,
    string NameAr,
    string NameEn,
    Guid? ProjectId = null);

public sealed record UpdateHolidayRequest(
    string? Kind = null,
    string? NameAr = null,
    string? NameEn = null);

public sealed record CoreLookupCurrencyDto(string Code, string NameAr, string NameEn, int Decimals);

public sealed record CoreLookupUnitDto(string Code, string NameAr, string NameEn, string Dimension);

public sealed record CoreLookupTaxCodeDto(Guid Id, string Code, string NameAr, string NameEn, string TaxType);

public sealed record CoreLookupsDto(
    IReadOnlyList<CoreLookupCurrencyDto> Currencies,
    IReadOnlyList<CoreLookupUnitDto> Units,
    IReadOnlyList<CoreLookupTaxCodeDto> TaxCodes,
    IReadOnlyList<string> PartyKinds,
    IReadOnlyList<string> ProjectTypes);
