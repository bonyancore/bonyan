using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Contracts.Queries;

public interface ITaxCodeProvider
{
    Task<Result<TaxRateResolutionDto>> ResolveAsync(
        string code,
        DateOnly onDate,
        CancellationToken ct = default);

    Task<Result<decimal>> ComputeTaxAsync(
        string taxCode,
        decimal baseAmount,
        string currencyCode,
        DateOnly onDate,
        CancellationToken ct = default);
}

public interface IFiscalCalendar
{
    Task<Result<FiscalPeriodDto>> PeriodOfAsync(
        DateOnly date,
        CancellationToken ct = default);

    Task<int?> YearOfAsync(
        DateOnly date,
        CancellationToken ct = default);

    Task<IReadOnlyList<FiscalPeriodDto>> PeriodsOfYearAsync(
        int yearLabel,
        CancellationToken ct = default);
}

public interface IExchangeRateProvider
{
    Task<Result<ExchangeRateResolutionDto>> GetRateAsync(
        string fromCurrency,
        string toCurrency,
        DateOnly onDate,
        string rateType = "spot",
        Guid? projectId = null,
        CancellationToken ct = default);
}
