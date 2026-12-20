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

internal sealed class ExchangeRateService(CoreDbContext db, ITenantContext tenantContext) : IExchangeRateService, IExchangeRateProvider
{
    public async Task<IReadOnlyList<ExchangeRateDto>> ListAsync(
        string? fromCurrency = null,
        string? toCurrency = null,
        string? rateType = null,
        Guid? projectId = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken ct = default)
    {
        var query = db.ExchangeRates.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(fromCurrency))
        {
            var f = fromCurrency.Trim().ToUpperInvariant();
            query = query.Where(r => r.FromCurrency == f);
        }

        if (!string.IsNullOrWhiteSpace(toCurrency))
        {
            var t = toCurrency.Trim().ToUpperInvariant();
            query = query.Where(r => r.ToCurrency == t);
        }

        if (!string.IsNullOrWhiteSpace(rateType))
        {
            var rt = rateType.Trim().ToLowerInvariant();
            query = query.Where(r => r.RateType == rt);
        }

        if (projectId.HasValue)
        {
            query = query.Where(r => r.ProjectId == projectId.Value);
        }

        if (fromDate.HasValue)
        {
            query = query.Where(r => r.RateDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(r => r.RateDate <= toDate.Value);
        }

        var rows = await query.OrderByDescending(r => r.RateDate).ToListAsync(ct).ConfigureAwait(false);
        return rows.Select(ToDto).ToArray();
    }

    public async Task<Result<ExchangeRateDto>> CreateAsync(CreateExchangeRateRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var validation = await ValidateRequestAsync(request, ct).ConfigureAwait(false);
        if (validation.IsFailure)
        {
            return Result.Failure<ExchangeRateDto>(validation.Error);
        }

        var entity = ExchangeRate.Create(
            Guid.CreateVersion7(),
            tenantContext.Current,
            request.FromCurrency,
            request.ToCurrency,
            request.RateType,
            request.Rate,
            request.RateDate,
            request.ValidToDate,
            request.SourceKind,
            request.Reference,
            request.ProjectId);

        db.ExchangeRates.Add(entity);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return Result.Success(ToDto(entity));
    }

    public async Task<Result<IReadOnlyList<ExchangeRateDto>>> BulkCreateAsync(
        IReadOnlyList<CreateExchangeRateRequest> requests,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(requests);

        var created = new List<ExchangeRate>(requests.Count);
        foreach (var req in requests)
        {
            var validation = await ValidateRequestAsync(req, ct).ConfigureAwait(false);
            if (validation.IsFailure)
            {
                return Result.Failure<IReadOnlyList<ExchangeRateDto>>(validation.Error);
            }

            var entity = ExchangeRate.Create(
                Guid.CreateVersion7(),
                tenantContext.Current,
                req.FromCurrency,
                req.ToCurrency,
                req.RateType,
                req.Rate,
                req.RateDate,
                req.ValidToDate,
                req.SourceKind,
                req.Reference,
                req.ProjectId);
            created.Add(entity);
        }

        db.ExchangeRates.AddRange(created);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return Result.Success<IReadOnlyList<ExchangeRateDto>>(created.Select(ToDto).ToArray());
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.ExchangeRates.SingleOrDefaultAsync(r => r.Id == id, ct).ConfigureAwait(false);
        if (entity is null)
        {
            return Result.Failure(Error.NotFound(CoreErrorCodes.FxRateNotFound, "Exchange rate not found."));
        }

        db.ExchangeRates.Remove(entity);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<Result<ExchangeRateResolutionDto>> GetRateAsync(
        string fromCurrency,
        string toCurrency,
        DateOnly onDate,
        string rateType = "spot",
        Guid? projectId = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(fromCurrency) || string.IsNullOrWhiteSpace(toCurrency))
        {
            return Result.Failure<ExchangeRateResolutionDto>(
                Error.Validation(CoreErrorCodes.FxRateInvalid, "Both currencies are required."));
        }

        var from = fromCurrency.Trim().ToUpperInvariant();
        var to = toCurrency.Trim().ToUpperInvariant();
        var normType = string.IsNullOrWhiteSpace(rateType) ? "spot" : rateType.Trim().ToLowerInvariant();

        if (from == to)
        {
            return Result.Success(new ExchangeRateResolutionDto(
                from, to, normType, 1m, onDate, 0, IsStale: false, IsInverse: false, projectId));
        }

        var maxAgeDays = await db.CompanySettings
            .AsNoTracking()
            .Select(s => (int?)s.FxMaxAgeDays)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false) ?? 7;

        var direct = await FindLatestAsync(from, to, onDate, normType, projectId, ct).ConfigureAwait(false);
        if (direct is not null)
        {
            var age = Math.Max(0, onDate.DayNumber - direct.RateDate.DayNumber);
            return Result.Success(new ExchangeRateResolutionDto(
                from, to, normType, direct.Rate, direct.RateDate, age, age > maxAgeDays, IsInverse: false, direct.ProjectId));
        }

        var inverse = await FindLatestAsync(to, from, onDate, normType, projectId, ct).ConfigureAwait(false);
        if (inverse is not null)
        {
            var age = Math.Max(0, onDate.DayNumber - inverse.RateDate.DayNumber);
            return Result.Success(new ExchangeRateResolutionDto(
                from, to, normType, Math.Round(1m / inverse.Rate, 8, MidpointRounding.AwayFromZero),
                inverse.RateDate, age, age > maxAgeDays, IsInverse: true, inverse.ProjectId));
        }

        return Result.Failure<ExchangeRateResolutionDto>(
            Error.NotFound(CoreErrorCodes.FxRateMissing, $"No {normType} exchange rate for {from}/{to} on {onDate:yyyy-MM-dd}."));
    }

    private async Task<ExchangeRate?> FindLatestAsync(
        string from,
        string to,
        DateOnly onDate,
        string rateType,
        Guid? projectId,
        CancellationToken ct)
    {
        var candidates = await db.ExchangeRates
            .AsNoTracking()
            .Where(r =>
                r.FromCurrency == from &&
                r.ToCurrency == to &&
                r.RateType == rateType &&
                r.RateDate <= onDate &&
                (r.ProjectId == null || (projectId != null && r.ProjectId == projectId)) &&
                (rateType == "spot" || r.ValidToDate == null || r.ValidToDate >= onDate))
            .OrderByDescending(r => r.ProjectId != null)
            .ThenByDescending(r => r.RateDate)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return candidates.FirstOrDefault();
    }

    private async Task<Result> ValidateRequestAsync(CreateExchangeRateRequest request, CancellationToken ct)
    {
        var from = request.FromCurrency?.Trim().ToUpperInvariant() ?? string.Empty;
        var to = request.ToCurrency?.Trim().ToUpperInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to) || from == to || request.Rate <= 0m)
        {
            return Result.Failure(Error.Validation(CoreErrorCodes.FxRateInvalid, "Invalid exchange rate payload."));
        }

        if (request.ValidToDate.HasValue && request.ValidToDate.Value < request.RateDate)
        {
            return Result.Failure(Error.Validation(CoreErrorCodes.FxRateInvalid, "ValidToDate cannot precede RateDate."));
        }

        var enabledCurrencies = await db.Currencies
            .AsNoTracking()
            .Where(c => (c.Code == from || c.Code == to) && c.IsEnabled)
            .Select(c => c.Code)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (!enabledCurrencies.Contains(from, StringComparer.Ordinal) ||
            !enabledCurrencies.Contains(to, StringComparer.Ordinal))
        {
            return Result.Failure(Error.Validation(
                CoreErrorCodes.CurrencyNotEnabled,
                "Both fromCurrency and toCurrency must be enabled in core.currencies."));
        }

        return Result.Success();
    }

    private static ExchangeRateDto ToDto(ExchangeRate r) => new(
        r.Id,
        r.FromCurrency,
        r.ToCurrency,
        r.RateType,
        r.Rate,
        r.RateDate,
        r.ValidToDate,
        r.SourceKind,
        r.Reference,
        r.ProjectId);
}
