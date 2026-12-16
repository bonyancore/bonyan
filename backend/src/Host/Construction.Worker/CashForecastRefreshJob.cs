using Construction.Cash.Core.Application.Ports;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Worker;

/// <summary>
/// CSH-202: refreshes the 13-week cash forecast for every project with open receivables or
/// payables. Projects are processed in pages; one failing project is logged and does not stop the
/// remaining projects. The job fails at the end if any project failed, so the run row is marked
/// failed for observability. The refresh service serializes concurrent runs per project through a
/// PostgreSQL transaction advisory lock and writes the outbox events in the same transaction.
/// </summary>
internal sealed class CashForecastRefreshJob(
    IServiceScopeFactory scopeFactory,
    ILogger<CashForecastRefreshJob> logger) : IJob
{
    internal const int DefaultBatchSize = 100;
    private const int DefaultWeeks = 13;

    public string ModuleCode => "cash";

    public string JobName => "cash_forecast_refresh";

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(5);

    public string? Cron => "0 6 * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider
            .GetRequiredService<ITenantSetter>()
            .BeginScope(new TenantId(context.TenantId.Value));

        var directory = scope.ServiceProvider.GetRequiredService<ICashForecastProjectDirectory>();
        var forecast = scope.ServiceProvider.GetRequiredService<ICashForecastService>();
        var tenantId = context.TenantId.Value;
        var startWeek = CurrentWeekStart(context.Clock);

        var failedProjects = 0;
        var offset = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var batch = await directory.GetOpenProjectIdsAsync(
                tenantId, offset, DefaultBatchSize, cancellationToken).ConfigureAwait(false);
            if (batch.Count == 0)
            {
                break;
            }

            foreach (var projectId in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    await forecast.RefreshForecastAsync(
                        tenantId, projectId, startWeek, DefaultWeeks,
                        floorAmount: 0m, cancellationToken).ConfigureAwait(false);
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
                        "Cash forecast refresh failed for tenant {TenantId}, project {ProjectId}.",
                        tenantId, projectId);
                }
            }

            offset += batch.Count;
            if (batch.Count < DefaultBatchSize)
            {
                break;
            }
        }

        if (failedProjects > 0)
        {
            throw new InvalidOperationException(
                $"Cash forecast refresh completed with {failedProjects} failed project(s).");
        }
    }

    /// <summary>
    /// Spec 10: week 1 starts on Saturday (tenant locale default). Returns the Saturday on or
    /// before the tenant's current date.
    /// </summary>
    internal static DateOnly CurrentWeekStart(IClock clock)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var daysSinceSaturday = ((int)today.DayOfWeek + 1) % 7;
        return today.AddDays(-daysSinceSaturday);
    }
}
