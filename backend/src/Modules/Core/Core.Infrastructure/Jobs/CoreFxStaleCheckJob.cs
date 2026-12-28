using System.Globalization;
using Construction.Core.Contracts;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Core.Infrastructure.Jobs;

/// <summary>
/// Spec 02 §9 (<c>core_fx_stale_check</c>): runs daily at 07:00 in the tenant's timezone.
/// Checks each enabled foreign currency against <c>company_settings.fx_max_age_days</c> and
/// notifies <c>COR_FX_STALE</c> when the latest spot rate is stale or missing.
/// </summary>
public sealed class CoreFxStaleCheckJob(IServiceScopeFactory scopeFactory) : IJob
{
    public const string Name = "core_fx_stale_check";
    public const string TemplateFxStale = "COR_FX_STALE";

    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    public string ModuleCode => ModuleInfo.Code;

    public string JobName => Name;

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(2);

    public string? Cron => "0 7 * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var tenantScope = tenantSetter.BeginScope(context.TenantId);

        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<CoreFxStaleCheckJob>>();

        var settings = await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (settings is null)
        {
            return;
        }

        var foreignCurrencies = await db.Currencies
            .AsNoTracking()
            .Where(c => c.IsEnabled && c.Code != settings.BaseCurrency)
            .Select(c => c.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (foreignCurrencies.Count == 0)
        {
            return;
        }

        var today = CoreJobSupport.TenantToday(context.Clock.UtcNow, context.TimeZoneId);
        var todayText = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        foreach (var currency in foreignCurrencies)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var latestDate = await db.ExchangeRates
                .AsNoTracking()
                .Where(r =>
                    r.RateType == "spot" &&
                    r.RateDate <= today &&
                    ((r.FromCurrency == currency && r.ToCurrency == settings.BaseCurrency) ||
                     (r.FromCurrency == settings.BaseCurrency && r.ToCurrency == currency)))
                .Select(r => (DateOnly?)r.RateDate)
                .OrderByDescending(d => d)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            var ageDays = latestDate.HasValue
                ? today.DayNumber - latestDate.Value.DayNumber
                : settings.FxMaxAgeDays + 1;

            if (ageDays <= settings.FxMaxAgeDays)
            {
                continue;
            }

            await CoreJobSupport.NotifyPermissionHoldersAsync(
                _scopeFactory,
                scope.ServiceProvider,
                context.TenantId,
                CorePermissions.ExchangeRateManage,
                TemplateFxStale,
                $"{currency}:{todayText}",
                "/system/master-data?adminTab=exchangeRates",
                "currency",
                null,
                new Dictionary<string, object?>
                {
                    ["currency"] = currency,
                    ["days"] = ageDays
                },
                logger,
                cancellationToken).ConfigureAwait(false);
        }
    }
}
