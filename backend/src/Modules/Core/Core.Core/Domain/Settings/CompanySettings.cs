using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Settings;

public sealed class CompanySettings : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    public static readonly string[] ValidNumerals = ["western", "arabic_indic"];
    public static readonly string[] ValidCalendars = ["gregorian", "hijri"];
    public static readonly string[] ValidLanguages = ["ar", "en"];

    private CompanySettings() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string LegalNameAr { get; private set; } = default!;
    public string? LegalNameEn { get; private set; }
    public string? TradeName { get; private set; }
    public string? CommercialRegisterNo { get; private set; }
    public string? TaxRegistrationNo { get; private set; }
    public string? TaxOffice { get; private set; }
    public string? AddressAr { get; private set; }
    public string? AddressEn { get; private set; }
    public string? City { get; private set; }
    public string? Governorate { get; private set; }
    public string CountryCode { get; private set; } = "EG";
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? Website { get; private set; }
    public Guid? LogoFileId { get; private set; }
    public string BaseCurrency { get; private set; } = "EGP";
    public string DefaultTimezone { get; private set; } = "Africa/Cairo";
    public string DefaultLanguage { get; private set; } = "ar";
    public string NumeralSystem { get; private set; } = "western";
    public string CalendarDisplay { get; private set; } = "gregorian";
    public int FiscalYearStartMonth { get; private set; } = 1;
    public int[] WeekendDays { get; private set; } = [5, 6];
    public Guid? DefaultVatTaxCodeId { get; private set; }
    public int? DefaultPaymentTermsDays { get; private set; }
    public bool PartyReviewRequired { get; private set; }
    public bool MaterialReviewRequired { get; private set; }
    public int FxMaxAgeDays { get; private set; } = 7;
    public bool ScheduleRequiredForGoLive { get; private set; }
    public string? SeedVersion { get; private set; }
    public DateTimeOffset? OnboardingCompletedAt { get; private set; }

    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static CompanySettings CreateDefault(Guid id, TenantId tenantId)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id cannot be empty.", nameof(id));
        }
        tenantId.EnsureValid();

        return new CompanySettings
        {
            Id = id,
            TenantId = tenantId,
            LegalNameAr = "الشركة",
            CountryCode = "EG",
            BaseCurrency = "EGP",
            DefaultTimezone = "Africa/Cairo",
            DefaultLanguage = "ar",
            NumeralSystem = "western",
            CalendarDisplay = "gregorian",
            FiscalYearStartMonth = 1,
            WeekendDays = [5, 6],
            FxMaxAgeDays = 7
        };
    }

    public void UpdateIdentity(
        string? legalNameAr,
        string? legalNameEn,
        string? tradeName,
        string? commercialRegisterNo,
        string? taxRegistrationNo,
        string? taxOffice,
        string? addressAr,
        string? addressEn,
        string? city,
        string? governorate,
        string? countryCode,
        string? phone,
        string? email,
        string? website,
        Guid? logoFileId)
    {
        if (!string.IsNullOrWhiteSpace(legalNameAr))
        {
            LegalNameAr = legalNameAr.Trim();
        }

        if (legalNameEn is not null)
        {
            LegalNameEn = string.IsNullOrWhiteSpace(legalNameEn) ? null : legalNameEn.Trim();
        }

        if (tradeName is not null)
        {
            TradeName = string.IsNullOrWhiteSpace(tradeName) ? null : tradeName.Trim();
        }

        if (commercialRegisterNo is not null)
        {
            CommercialRegisterNo = string.IsNullOrWhiteSpace(commercialRegisterNo) ? null : commercialRegisterNo.Trim();
        }

        if (taxRegistrationNo is not null)
        {
            TaxRegistrationNo = string.IsNullOrWhiteSpace(taxRegistrationNo) ? null : taxRegistrationNo.Trim();
        }

        if (taxOffice is not null)
        {
            TaxOffice = string.IsNullOrWhiteSpace(taxOffice) ? null : taxOffice.Trim();
        }

        if (addressAr is not null)
        {
            AddressAr = string.IsNullOrWhiteSpace(addressAr) ? null : addressAr.Trim();
        }

        if (addressEn is not null)
        {
            AddressEn = string.IsNullOrWhiteSpace(addressEn) ? null : addressEn.Trim();
        }

        if (city is not null)
        {
            City = string.IsNullOrWhiteSpace(city) ? null : city.Trim();
        }

        if (governorate is not null)
        {
            Governorate = string.IsNullOrWhiteSpace(governorate) ? null : governorate.Trim();
        }

        if (!string.IsNullOrWhiteSpace(countryCode))
        {
            CountryCode = countryCode.Trim().ToUpperInvariant();
        }

        if (phone is not null)
        {
            Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        }

        if (email is not null)
        {
            Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        }

        if (website is not null)
        {
            Website = string.IsNullOrWhiteSpace(website) ? null : website.Trim();
        }

        if (logoFileId.HasValue)
        {
            LogoFileId = logoFileId;
        }
    }

    public void UpdateDefaults(
        string? baseCurrency,
        string? defaultTimezone,
        string? defaultLanguage,
        string? numeralSystem,
        string? calendarDisplay,
        int? fiscalYearStartMonth,
        int[]? weekendDays,
        Guid? defaultVatTaxCodeId,
        int? defaultPaymentTermsDays,
        bool? partyReviewRequired,
        bool? materialReviewRequired,
        int? fxMaxAgeDays,
        bool? scheduleRequiredForGoLive,
        DateTimeOffset? onboardingCompletedAt)
    {
        if (!string.IsNullOrWhiteSpace(baseCurrency))
        {
            BaseCurrency = baseCurrency.Trim().ToUpperInvariant();
        }

        if (!string.IsNullOrWhiteSpace(defaultTimezone))
        {
            DefaultTimezone = defaultTimezone.Trim();
        }

        if (!string.IsNullOrWhiteSpace(defaultLanguage))
        {
            var lang = defaultLanguage.Trim().ToLowerInvariant();
            if (!ValidLanguages.Contains(lang, StringComparer.Ordinal))
            {
                throw new ArgumentException($"Invalid default language '{defaultLanguage}'.", nameof(defaultLanguage));
            }
            DefaultLanguage = lang;
        }

        if (!string.IsNullOrWhiteSpace(numeralSystem))
        {
            var num = numeralSystem.Trim().ToLowerInvariant();
            if (!ValidNumerals.Contains(num, StringComparer.Ordinal))
            {
                throw new ArgumentException($"Invalid numeral system '{numeralSystem}'.", nameof(numeralSystem));
            }
            NumeralSystem = num;
        }

        if (!string.IsNullOrWhiteSpace(calendarDisplay))
        {
            var cal = calendarDisplay.Trim().ToLowerInvariant();
            if (!ValidCalendars.Contains(cal, StringComparer.Ordinal))
            {
                throw new ArgumentException($"Invalid calendar display '{calendarDisplay}'.", nameof(calendarDisplay));
            }
            CalendarDisplay = cal;
        }

        if (fiscalYearStartMonth.HasValue)
        {
            if (fiscalYearStartMonth.Value < 1 || fiscalYearStartMonth.Value > 12)
            {
                throw new ArgumentOutOfRangeException(nameof(fiscalYearStartMonth), "FiscalYearStartMonth must be 1-12.");
            }
            FiscalYearStartMonth = fiscalYearStartMonth.Value;
        }

        if (weekendDays is not null)
        {
            if (weekendDays.Any(d => d < 1 || d > 7))
            {
                throw new ArgumentException("Weekend days must use ISO day numbers 1..7.", nameof(weekendDays));
            }
            WeekendDays = weekendDays.Distinct().Order().ToArray();
        }

        if (defaultVatTaxCodeId.HasValue)
        {
            DefaultVatTaxCodeId = defaultVatTaxCodeId;
        }

        if (defaultPaymentTermsDays.HasValue)
        {
            if (defaultPaymentTermsDays.Value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(defaultPaymentTermsDays));
            }
            DefaultPaymentTermsDays = defaultPaymentTermsDays.Value;
        }

        if (partyReviewRequired.HasValue)
        {
            PartyReviewRequired = partyReviewRequired.Value;
        }

        if (materialReviewRequired.HasValue)
        {
            MaterialReviewRequired = materialReviewRequired.Value;
        }

        if (fxMaxAgeDays.HasValue)
        {
            if (fxMaxAgeDays.Value < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(fxMaxAgeDays));
            }
            FxMaxAgeDays = fxMaxAgeDays.Value;
        }

        if (scheduleRequiredForGoLive.HasValue)
        {
            ScheduleRequiredForGoLive = scheduleRequiredForGoLive.Value;
        }

        if (onboardingCompletedAt.HasValue)
        {
            OnboardingCompletedAt = onboardingCompletedAt.Value;
        }
    }
}
