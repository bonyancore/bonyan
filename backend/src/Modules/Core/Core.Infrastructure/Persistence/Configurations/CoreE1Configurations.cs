using Construction.Core.Core.Domain.Settings;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class CompanySettingsConfiguration : IEntityTypeConfiguration<CompanySettings>
{
    public void Configure(EntityTypeBuilder<CompanySettings> b)
    {
        b.ToTable("company_settings", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_company_settings_fiscal_start", "fiscal_year_start_month BETWEEN 1 AND 12");
            t.HasCheckConstraint("ck_company_settings_numeral", "numeral_system IN ('western','arabic_indic')");
            t.HasCheckConstraint("ck_company_settings_calendar", "calendar_display IN ('gregorian','hijri')");
            t.HasCheckConstraint("ck_company_settings_fx_age", "fx_max_age_days >= 1");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.LegalNameAr).IsRequired();
        b.Property(x => x.CountryCode).IsRequired();
        b.Property(x => x.BaseCurrency).IsRequired();
        b.Property(x => x.DefaultTimezone).IsRequired();
        b.Property(x => x.DefaultLanguage).IsRequired();
        b.Property(x => x.NumeralSystem).IsRequired();
        b.Property(x => x.CalendarDisplay).IsRequired();
        b.Property(x => x.FiscalYearStartMonth).IsRequired();
        b.Property(x => x.WeekendDays).HasColumnType("integer[]").IsRequired();
        b.Property(x => x.FxMaxAgeDays).IsRequired();
        b.Property(x => x.RowVersion).IsRowVersion();

        b.HasIndex(x => x.TenantId).IsUnique();
    }
}

internal sealed class CurrencyConfiguration : IEntityTypeConfiguration<Currency>
{
    public void Configure(EntityTypeBuilder<Currency> b)
    {
        b.ToTable("currencies", CoreDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.Code).IsRequired();
        b.Property(x => x.NameAr).IsRequired();
        b.Property(x => x.NameEn).IsRequired();

        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

internal sealed class TaxCodeConfiguration : IEntityTypeConfiguration<TaxCode>
{
    public void Configure(EntityTypeBuilder<TaxCode> b)
    {
        b.ToTable("tax_codes", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_tax_codes_type", "tax_type IN ('vat','withholding','stamp','other')");
            t.HasCheckConstraint("ck_tax_codes_applies_to", "applies_to IN ('purchases','sales','both')");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.Code).IsRequired();
        b.Property(x => x.NameAr).IsRequired();
        b.Property(x => x.NameEn).IsRequired();
        b.Property(x => x.TaxType).IsRequired();
        b.Property(x => x.AppliesTo).IsRequired();

        b.HasMany(x => x.Rates)
            .WithOne()
            .HasForeignKey(r => r.TaxCodeId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.TaxType, x.AppliesTo })
            .HasFilter("is_default = true")
            .IsUnique();
    }
}

internal sealed class TaxCodeRateConfiguration : IEntityTypeConfiguration<TaxCodeRate>
{
    public void Configure(EntityTypeBuilder<TaxCodeRate> b)
    {
        b.ToTable("tax_code_rates", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_tax_code_rates_percent", "rate_percent >= 0 AND rate_percent <= 100");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.RatePercent).HasPrecision(9, 4).IsRequired();

        b.HasIndex(x => new { x.TenantId, x.TaxCodeId, x.EffectiveFrom }).IsUnique();
    }
}

internal sealed class FiscalYearConfiguration : IEntityTypeConfiguration<FiscalYear>
{
    public void Configure(EntityTypeBuilder<FiscalYear> b)
    {
        b.ToTable("fiscal_years", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_fiscal_years_dates", "end_date >= start_date");
            t.HasCheckConstraint("ck_fiscal_years_status", "status IN ('planned','current','past')");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.Status).IsRequired();

        b.HasMany(x => x.Periods)
            .WithOne()
            .HasForeignKey(p => p.FiscalYearId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(x => new { x.TenantId, x.YearLabel }).IsUnique();
    }
}

internal sealed class FiscalPeriodConfiguration : IEntityTypeConfiguration<FiscalPeriod>
{
    public void Configure(EntityTypeBuilder<FiscalPeriod> b)
    {
        b.ToTable("fiscal_periods", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_fiscal_periods_no", "period_no BETWEEN 1 AND 13");
            t.HasCheckConstraint("ck_fiscal_periods_dates", "end_date >= start_date");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.NameAr).IsRequired();
        b.Property(x => x.NameEn).IsRequired();

        b.HasIndex(x => new { x.TenantId, x.FiscalYearId, x.PeriodNo }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.StartDate, x.EndDate });
    }
}

internal sealed class ExchangeRateConfiguration : IEntityTypeConfiguration<ExchangeRate>
{
    public void Configure(EntityTypeBuilder<ExchangeRate> b)
    {
        b.ToTable("exchange_rates", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_exchange_rates_type", "rate_type IN ('spot','contract','budget')");
            t.HasCheckConstraint("ck_exchange_rates_source", "source_kind IN ('manual','import','feed','bank_quote')");
            t.HasCheckConstraint("ck_exchange_rates_rate", "rate > 0");
            t.HasCheckConstraint("ck_exchange_rates_distinct", "from_currency <> to_currency");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.FromCurrency).IsRequired();
        b.Property(x => x.ToCurrency).IsRequired();
        b.Property(x => x.RateType).IsRequired();
        b.Property(x => x.Rate).HasPrecision(18, 8).IsRequired();
        b.Property(x => x.SourceKind).IsRequired();

        b.HasIndex(x => new { x.TenantId, x.FromCurrency, x.ToCurrency, x.RateType, x.RateDate });
    }
}

internal sealed class HolidayConfiguration : IEntityTypeConfiguration<Holiday>
{
    public void Configure(EntityTypeBuilder<Holiday> b)
    {
        b.ToTable("holidays", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_holidays_scope", "scope IN ('company','project')");
            t.HasCheckConstraint("ck_holidays_kind", "kind IN ('holiday','working_day')");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.Scope).IsRequired();
        b.Property(x => x.Kind).IsRequired();
        b.Property(x => x.NameAr).IsRequired();
        b.Property(x => x.NameEn).IsRequired();

        b.HasIndex(x => new { x.TenantId, x.Scope, x.ProjectId, x.HolidayDate });
    }
}
