using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Worker;

/// <summary>
/// Schedules registered jobs per queue on independent loops (PLT-212 / PLT-231 / PLT-235).
/// Each queue tracks its next due instant using <see cref="CronSchedule"/> (Cronos) so slow jobs in
/// one queue never block other queues, and missed windows catch up per <see cref="IJob.CatchUpPolicy"/>.
/// </summary>
public sealed class JobSchedulerHostedService(
    JobCatalog catalog,
    JobRunner runner,
    IServiceScopeFactory scopeFactory,
    ILogger<JobSchedulerHostedService> logger,
    IClock? clock = null) : BackgroundService
{
    private static readonly TimeSpan MinDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);
    private readonly IClock _clock = clock ?? new SystemClock();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (catalog.Jobs.Count == 0)
        {
            return;
        }

        var queues = catalog.Jobs
            .GroupBy(j => j.Queue, StringComparer.Ordinal)
            .Select(g => (Queue: g.Key, Jobs: (IReadOnlyList<IJob>)g.ToList()))
            .ToList();

        var loops = queues
            .Select(q => RunQueueLoopAsync(q.Queue, q.Jobs, stoppingToken))
            .ToArray();

        await Task.WhenAll(loops).ConfigureAwait(false);
    }

    private async Task RunQueueLoopAsync(
        string queue,
        IReadOnlyList<IJob> jobs,
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = MaxDelay;
            try
            {
                delay = await TickQueueAsync(jobs, stoppingToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Job scheduler queue {Queue} tick failed", queue);
            }

            if (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    internal async Task TickAsync(CancellationToken cancellationToken)
    {
        if (catalog.Jobs.Count == 0)
        {
            return;
        }

        var queues = catalog.Jobs
            .GroupBy(j => j.Queue, StringComparer.Ordinal)
            .Select(g => (IReadOnlyList<IJob>)g.ToList())
            .ToList();

        await Task.WhenAll(queues.Select(jobs => TickQueueAsync(jobs, cancellationToken)))
            .ConfigureAwait(false);
    }

    internal async Task<TimeSpan> TickQueueAsync(
        IReadOnlyList<IJob> jobs,
        CancellationToken cancellationToken)
    {
        if (jobs.Count == 0)
        {
            return MaxDelay;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetService<PlatformDbContext>();
        if (db is null)
        {
            return MaxDelay;
        }

        var tenantRows = await db.Tenants
            .AsNoTracking()
            .Where(t => t.Status == "active" || t.Status == "trial")
            .Select(t => new { t.Id, t.TimeZone })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var now = _clock.UtcNow;
        DateTimeOffset? earliestNext = null;

        foreach (var tenant in tenantRows)
        {
            var tz = (string?)tenant.TimeZone;
            foreach (var job in jobs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    // Cron is evaluated in the tenant's time zone with bounded catch-up; a window runs at most once.
                    await runner.TryRunScheduledAsync(job, new TenantId(tenant.Id), tz, cancellationToken)
                        .ConfigureAwait(false);

                    if (job.Cron is not null)
                    {
                        var next = CronSchedule.Parse(job.Cron).GetNextOccurrence(now, tz);
                        if (next.HasValue && (earliestNext is null || next.Value < earliestNext.Value))
                        {
                            earliestNext = next.Value;
                        }
                    }
                }
                catch (NotSupportedException ex)
                {
                    logger.LogError(
                        ex,
                        "Job {Job} has an invalid cron expression {Cron}",
                        job.JobName,
                        job.Cron);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Job {Job} failed for tenant {TenantId}", job.JobName, tenant.Id);
                }
            }
        }

        if (earliestNext is null)
        {
            return MaxDelay;
        }

        var wait = earliestNext.Value - _clock.UtcNow;
        if (wait < MinDelay)
        {
            return MinDelay;
        }

        return wait > MaxDelay ? MaxDelay : wait;
    }
}
