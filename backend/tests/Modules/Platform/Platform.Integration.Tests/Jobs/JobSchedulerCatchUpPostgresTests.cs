using System.Data.Common;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Domain.Jobs;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.Jobs;

/// <summary>
/// PLT-212 / PLT-231 / PLT-235: Real PostgreSQL proofs for Cronos scheduling,
/// <see cref="PostgresJobRunStore.GetLastScheduledWindowAsync"/>, and missed-window catch-up across restarts.
/// </summary>
[Collection("PlatformPostgres")]
public sealed class JobSchedulerCatchUpPostgresTests(PlatformPostgresFixture fixture)
{
    private Func<CancellationToken, Task<DbConnection>> AppConnectionFactory() =>
        async ct =>
        {
            var conn = new NpgsqlConnection(fixture.AppConnectionString);
            await conn.OpenAsync(ct).ConfigureAwait(false);
            return conn;
        };

    private sealed class MutableClock(DateTimeOffset start) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = start;
    }

    private sealed class CountingJob(string jobName, string cron, JobCatchUpPolicy policy = JobCatchUpPolicy.LatestMissed) : IJob
    {
        public string ModuleCode => "platform";
        public string JobName => jobName;
        public string Queue => JobQueues.Default;
        public TimeSpan Timeout => TimeSpan.FromSeconds(10);
        public string? Cron => cron;
        public JobCatchUpPolicy CatchUpPolicy => policy;
        public int Runs { get; private set; }

        public Task RunAsync(JobContext context, CancellationToken cancellationToken)
        {
            Runs++;
            return Task.CompletedTask;
        }
    }

    [PostgresFact]
    public async Task CronosJob_RunsEveryMinute_CatchesUpAfterDowntime_AndNeverDuplicatesWindow()
    {
        if (!fixture.Enabled) return;

        var tenantId = TenantId.From(Guid.CreateVersion7());
        var factory = AppConnectionFactory();
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var job = new CountingJob("plt212_minute_catchup", "* * * * *", JobCatchUpPolicy.LatestMissed);

        var runner1 = new JobRunner(
            new PostgresJobRunStore(factory),
            new PostgresJobLock(factory),
            new SettableTenantContext(),
            new DictionaryTenantJobEnablement(),
            clock);

        var first = await runner1.TryRunScheduledAsync(job, tenantId, "UTC");
        Assert.NotNull(first);
        Assert.Equal(JobRunStatus.Succeeded, first!.Status);
        Assert.Equal(1, job.Runs);

        // Simulate worker restart with a brand-new runner and 5 minutes of downtime.
        clock.UtcNow = new DateTimeOffset(2026, 12, 20, 10, 5, 20, TimeSpan.Zero);
        var runner2 = new JobRunner(
            new PostgresJobRunStore(factory),
            new PostgresJobLock(factory),
            new SettableTenantContext(),
            new DictionaryTenantJobEnablement(),
            clock);

        var caughtUp = await runner2.TryRunScheduledAsync(job, tenantId, "UTC");
        Assert.NotNull(caughtUp);
        Assert.Equal(2, job.Runs);

        // Re-running inside the same window must not execute twice.
        clock.UtcNow = new DateTimeOffset(2026, 12, 20, 10, 5, 45, TimeSpan.Zero);
        Assert.Null(await runner2.TryRunScheduledAsync(job, tenantId, "UTC"));
        Assert.Equal(2, job.Runs);
    }

    [PostgresFact]
    public async Task GetLastScheduledWindowAsync_EnforcesTenantIsolationUnderAppRole()
    {
        if (!fixture.Enabled) return;

        var tenantA = TenantId.From(Guid.CreateVersion7());
        var tenantB = TenantId.From(Guid.CreateVersion7());
        var factory = AppConnectionFactory();
        var store = new PostgresJobRunStore(factory);
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 20, 10, 15, 0, TimeSpan.Zero));
        var job = new CountingJob("plt212_step_rls", "*/15 * * * *");

        var runner = new JobRunner(
            store,
            new PostgresJobLock(factory),
            new SettableTenantContext(),
            new DictionaryTenantJobEnablement(),
            clock);

        var run = await runner.TryRunScheduledAsync(job, tenantA, "UTC");
        Assert.NotNull(run);

        var lastA = await store.GetLastScheduledWindowAsync(tenantA.Value, job.JobName);
        var lastB = await store.GetLastScheduledWindowAsync(tenantB.Value, job.JobName);

        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 15, 0, TimeSpan.Zero), lastA);
        Assert.Null(lastB);
    }
}
