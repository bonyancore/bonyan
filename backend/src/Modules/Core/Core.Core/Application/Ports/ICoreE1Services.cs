using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

public interface ICompanySettingsService
{
    Task<CompanySettingsDto> GetAsync(CancellationToken ct = default);
    Task<Result<CompanySettingsDto>> UpdateAsync(UpdateCompanySettingsRequest request, uint? expectedRowVersion = null, CancellationToken ct = default);
    Task<IReadOnlyList<CurrencyDto>> ListCurrenciesAsync(CancellationToken ct = default);
    Task<Result<CurrencyDto>> UpsertCurrencyAsync(UpsertCurrencyRequest request, CancellationToken ct = default);
    Task<Result<CurrencyDto>> ToggleCurrencyAsync(string code, bool isEnabled, CancellationToken ct = default);
}

public interface ITaxCodeService
{
    Task<IReadOnlyList<TaxCodeDto>> ListAsync(string? taxType = null, bool? isActive = null, CancellationToken ct = default);
    Task<Result<TaxCodeDto>> CreateAsync(CreateTaxCodeRequest request, CancellationToken ct = default);
    Task<Result<TaxCodeDto>> UpdateAsync(Guid id, UpdateTaxCodeRequest request, CancellationToken ct = default);
    Task<Result<TaxCodeDto>> AddRateAsync(Guid id, AddTaxCodeRateRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(Guid id, CancellationToken ct = default);
}

public interface IFiscalCalendarService
{
    Task<IReadOnlyList<FiscalYearDto>> ListYearsAsync(CancellationToken ct = default);
    Task<Result<FiscalYearDto>> CreateYearAsync(CreateFiscalYearRequest request, CancellationToken ct = default);
    Task<Result<FiscalYearDto>> GeneratePeriodsAsync(Guid yearId, bool includeAdjustmentPeriod = false, CancellationToken ct = default);
    Task<IReadOnlyList<FiscalPeriodDto>> ListPeriodsAsync(int? yearLabel = null, CancellationToken ct = default);
    Task<Result> DeleteYearAsync(Guid id, CancellationToken ct = default);
}

public interface IExchangeRateService
{
    Task<IReadOnlyList<ExchangeRateDto>> ListAsync(
        string? fromCurrency = null,
        string? toCurrency = null,
        string? rateType = null,
        Guid? projectId = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken ct = default);

    Task<Result<ExchangeRateDto>> CreateAsync(CreateExchangeRateRequest request, CancellationToken ct = default);
    Task<Result<IReadOnlyList<ExchangeRateDto>>> BulkCreateAsync(IReadOnlyList<CreateExchangeRateRequest> requests, CancellationToken ct = default);
    Task<Result> DeleteAsync(Guid id, CancellationToken ct = default);
}

public interface IHolidayService
{
    Task<IReadOnlyList<HolidayDto>> ListAsync(Guid? projectId = null, int? year = null, CancellationToken ct = default);
    Task<Result<HolidayDto>> CreateAsync(CreateHolidayRequest request, CancellationToken ct = default);
    Task<Result<HolidayDto>> UpdateAsync(Guid id, UpdateHolidayRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(Guid id, CancellationToken ct = default);
}

public interface ICoreHousekeepingService
{
    Task<Result<IReadOnlyList<ReferenceUsage>>> CheckReferenceUsageAsync(
        string entityType, Guid entityId, CancellationToken ct = default);
    Task<CoreLookupsDto> GetLookupsAsync(CancellationToken ct = default);
}
