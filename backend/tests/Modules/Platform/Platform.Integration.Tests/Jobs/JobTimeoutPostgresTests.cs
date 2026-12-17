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
/// PLT-203: Real PostgreSQL 18 proofs for <see cref="PostgresJobRunStore"/> timeout persistence
/// and <see cref="PostgresJobLock"/> advisory lock release/recovery after timeout or crash.
/// </summary>
[Collection("PlatformPostgres")]
public sealed class JobTimeoutPostgresTests(PlatformPostgresFixture fixture)
{
    private Func<CancellationToken, Task<DbConnection>> AppConnectionFactory() =>
        async ct =>
        {
            var conn = new NpgsqlConnection(fixture.AppConnectionString);
            await conn.OpenAsync(ct).ConfigureAwait(false);
            return conn;
        };

    [PostgresFact]
    public async Task RunAsync_ExceedsTimeout_PersistsTimedOutInPostgres_AndReleasesLock()
    {
        if (!fixture.Enabled) return;

        var tenantId = TenantId.From(Guid.CreateVersion7());
        var factory = AppConnectionFactory();
        var runStore = new PostgresJobRunStore(factory);
        var jobLock = new PostgresJobLock(factory);
        var tenantSetter = new SettableTenantContext();
        var runner = new JobRunner(
            runStore,
            jobLock,
            tenantSetter,
            new DictionaryTenantJobEnablement(),
            new SystemClock());

        var slowJob = new DelayTestJob("plt203_slow_timeout", TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(100));
        var timedOutRun = await runner.RunAsync(slowJob, tenantId);

        Assert.Equal(JobRunStatus.TimedOut, timedOutRun.Status);
        Assert.Equal("platform.job_timed_out", timedOutRun.ErrorCode);
        Assert.NotNull(timedOutRun.FinishedAt);

        var persisted = await runStore.GetAsync(tenantId.Value, timedOutRun.Id);
        Assert.NotNull(persisted);
        Assert.Equal(JobRunStatus.TimedOut, persisted!.Status);
        Assert.Equal("platform.job_timed_out", persisted.ErrorCode);
        Assert.NotNull(persisted.FinishedAt);

        // Advisory lock must be released on timeout so the next run for the same (tenant, job) succeeds.
        var fastJob = new DelayTestJob("plt203_slow_timeout", TimeSpan.FromMilliseconds(10), TimeSpan.FromSeconds(5));
        var recoveredRun = await runner.RunAsync(fastJob, tenantId);
        Assert.Equal(JobRunStatus.Succeeded, recoveredRun.Status);
    }

    [PostgresFact]
    public async Task PostgresJobLock_RecoversImmediately_WhenPreviousWorkerLeaseDrops()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.CreateVersion7();
        var jobName = "plt203_crash_recovery";
        var jobLock = new PostgresJobLock(AppConnectionFactory());

        var lease1 = await jobLock.TryAcquireAsync(jobName, tenantId);
        Assert.NotNull(lease1);

        // While lease1 is active, a second worker cannot acquire the same lock.
        var contended = await jobLock.TryAcquireAsync(jobName, tenantId);
        Assert.Null(contended);

        // Simulating worker termination/lease disposal releases the session advisory lock.
        await lease1!.DisposeAsync();

        var lease2 = await jobLock.TryAcquireAsync(jobName, tenantId);
        Assert.NotNull(lease2);
        await lease2!.DisposeAsync();
    }

    private sealed class DelayTestJob(string jobName, TimeSpan delay, TimeSpan timeout) : IJob
    {
        public string ModuleCode => "platform";
        public string JobName => jobName;
        public string Queue => JobQueues.Default;
        public TimeSpan Timeout => timeout;
        public string? Cron => null;

        public Task RunAsync(JobContext context, CancellationToken cancellationToken) =>
            Task.Delay(delay, cancellationToken);
    }
}
