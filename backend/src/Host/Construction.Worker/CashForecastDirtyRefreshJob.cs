using Construction.Cash.Core.Application.Ports;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Worker;

/// <summary>
/// CSH-202: refreshes forecasts marked dirty by receivable/payable changes once the 60-second
/// debounce window has passed (Spec 10 BR-CSH-34). Each project refresh is claimed and published
/// atomically by <see cref="ICashForecastService.RefreshDirtyForecastAsync"/>; dirty markers are
/// paged by keyset, and one failing project does not stop the others.
/// </summary>
internal sealed class CashForecastDirtyRefreshJob(
    IServiceScopeFactory scopeFactory,
    ILogger<CashForecastDirtyRefreshJob> logger) : IJob
{
    internal const int DebounceSeconds = 60;
    internal const int DefaultBatchSize = 100;
    private const int DefaultWeeks = 13;

    public string ModuleCode => "cash";

    public string JobName => "cash_forecast_dirty_refresh";

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(4);

    public string? Cron => "* * * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider
            .GetRequiredService<ITenantSetter>()
            .BeginScope(new TenantId(context.TenantId.Value));

        var dirtyRepository = scope.ServiceProvider.GetRequiredService<IForecastDirtyRepository>();
        var forecast = scope.ServiceProvider.GetRequiredService<ICashForecastService>();
        var tenantId = context.TenantId.Value;
        var dueBefore = context.Clock.UtcNow.AddSeconds(-DebounceSeconds);
        var startWeek = CashForecastRefreshJob.CurrentWeekStart(context.Clock);

        var failedProjects = 0;
        DateTimeOffset? afterDirtySince = null;
        Guid? afterProjectId = null;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var batch = await dirtyRepository.GetDueAsync(
                tenantId, dueBefore, afterDirtySince, afterProjectId, DefaultBatchSize, cancellationToken)
                .ConfigureAwait(false);
            if (batch.Count == 0)
            {
                break;
            }

            foreach (var item in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    await forecast.RefreshDirtyForecastAsync(
                        tenantId, item.ProjectId, startWeek, DefaultWeeks,
                        floorAmount: 0m, dueBefore, item.Version, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failedProjects++;
                    logger.LogError(
                        ex,
                        "Debounced cash forecast refresh failed for tenant {TenantId}, project {ProjectId}.",
                        tenantId, item.ProjectId);
                }
            }

            var last = batch[^1];
            afterDirtySince = last.DirtySince;
            afterProjectId = last.ProjectId;
            if (batch.Count < DefaultBatchSize)
            {
                break;
            }
        }

        if (failedProjects > 0)
        {
            throw new InvalidOperationException(
                $"Debounced cash forecast refresh completed with {failedProjects} failed project(s).");
        }
    }
}
