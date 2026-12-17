using Construction.Core.Contracts;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Core.Infrastructure.Jobs;

/// <summary>
/// Spec 02 §9 (<c>core_fiscal_year_reminder</c>): runs on 1 November (and refreshes year statuses).
/// If no fiscal year covers the next 90 days, notifies <c>COR_FISCAL_YEAR_MISSING</c>.
/// </summary>
public sealed class CoreFiscalYearReminderJob(IServiceScopeFactory scopeFactory) : IJob
{
    public const string Name = "core_fiscal_year_reminder";
    public const string TemplateFiscalYearMissing = "COR_FISCAL_YEAR_MISSING";
    private const int LookaheadDays = 90;

    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    public string ModuleCode => ModuleInfo.Code;

    public string JobName => Name;

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(2);

    public string? Cron => "0 7 1 11 *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var tenantScope = tenantSetter.BeginScope(context.TenantId);

        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<CoreFiscalYearReminderJob>>();

        var today = CoreJobSupport.TenantToday(context.Clock.UtcNow, context.TimeZoneId);
        var horizon = today.AddDays(LookaheadDays);

        var years = await db.FiscalYears.ToListAsync(cancellationToken).ConfigureAwait(false);
        var dirty = false;
        foreach (var year in years)
        {
            var prevStatus = year.Status;
            year.RefreshStatus(today);
            if (!string.Equals(prevStatus, year.Status, StringComparison.Ordinal))
            {
                dirty = true;
            }
        }

        if (dirty)
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var coversHorizon = years.Any(y => y.StartDate <= horizon && y.EndDate >= horizon);
        if (coversHorizon)
        {
            return;
        }

        await CoreJobSupport.NotifyPermissionHoldersAsync(
            _scopeFactory,
            scope.ServiceProvider,
            context.TenantId,
            CorePermissions.FiscalCalendarManage,
            TemplateFiscalYearMissing,
            today.Year.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "/core/fiscal-years",
            "fiscal_year",
            null,
            new Dictionary<string, object?>
            {
                ["year"] = horizon.Year
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }
}
