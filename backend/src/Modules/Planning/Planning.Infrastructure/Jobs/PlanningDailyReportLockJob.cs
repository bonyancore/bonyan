using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Construction.Planning.Core.Application.DailyReports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Planning.Infrastructure.Jobs;

/// <summary>
/// Locks each day's daily reports on D+1 at the project's configured lock hour. Runs hourly
/// because the lock hour is per project; a window/tenant advisory lock is provided by JobRunner.
/// </summary>
public sealed class PlanningDailyReportLockJob(
    IServiceScopeFactory scopeFactory,
    ILogger<PlanningDailyReportLockJob> logger) : IJob
{
    public const string Name = "planning_daily_report_lock";

    public string ModuleCode => "planning";
    public string JobName => Name;
    public string Queue => JobQueues.Default;
    public TimeSpan Timeout => TimeSpan.FromMinutes(5);
    public string? Cron => "0 * * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .BeginScope(new TenantId(context.TenantId.Value));
        var service = scope.ServiceProvider.GetRequiredService<IDailyReportService>();
        var locked = await service.LockDueReportsAsync(cancellationToken).ConfigureAwait(false);
        if (locked > 0 && logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Locked {Count} daily report(s) for tenant {TenantId}.", locked, context.TenantId.Value);
    }
}
