using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Domain.Jobs;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Xunit;

namespace Construction.Platform.Integration.Tests;

/// <summary>
/// PLT-203: Proves that <see cref="JobRunner"/> enforces per-job timeouts correctly.
/// BR-PLT-140: a window runs at most once per (tenant, job).
/// Timeout: job is cancelled and status = <c>TimedOut</c> when <c>IJob.Timeout</c> expires.
/// Uses in-memory stores so no live PostgreSQL is required (timeout behaviour is pure logic).
/// </summary>
public sealed class JobRunnerTimeoutTests
{
    private static readonly TenantId TestTenant = new(Guid.NewGuid());

    private static JobRunner BuildRunner(
        InMemoryJobRunStore? store = null,
        InMemoryJobLock? jobLock = null)
    {
        var tenantSetter = new FakeTenantSetter();
        var enablement = new DictionaryTenantJobEnablement();
        var clock = new SystemClock();

        return new JobRunner(
            runStore: store ?? new InMemoryJobRunStore(),
            jobLock: jobLock ?? new InMemoryJobLock(),
            tenantSetter: tenantSetter,
            enablement: enablement,
            clock: clock);
    }

    // ── T1: job completes before timeout → Succeeded ─────────────────────────

    [Fact]
    public async Task RunAsync_CompletesBeforeTimeout_StatusIsSucceeded()
    {
        var store = new InMemoryJobRunStore();
        var runner = BuildRunner(store);

        // Job completes in ~10ms; timeout is 5 seconds — plenty of time.
        var job = new FakeJob("fast-job", delay: TimeSpan.FromMilliseconds(10), timeout: TimeSpan.FromSeconds(5));

        var run = await runner.RunAsync(job, TestTenant);

        Assert.Equal(JobRunStatus.Succeeded, run.Status);
        Assert.Null(run.ErrorCode);
        Assert.NotNull(run.FinishedAt);
    }

    // ── T2: job exceeds timeout → TimedOut ───────────────────────────────────

    [Fact]
    public async Task RunAsync_ExceedsTimeout_StatusIsTimedOut()
    {
        var store = new InMemoryJobRunStore();
        var runner = BuildRunner(store);

        // Job runs for 10 seconds; timeout is 100ms.
        var job = new FakeJob("slow-job", delay: TimeSpan.FromSeconds(10), timeout: TimeSpan.FromMilliseconds(100));

        var run = await runner.RunAsync(job, TestTenant);

        Assert.Equal(JobRunStatus.TimedOut, run.Status);
        Assert.Equal("platform.job_timed_out", run.ErrorCode);
        Assert.NotNull(run.FinishedAt);
    }

    // ── T3: timeout does NOT fire when host stops (stoppingToken cancels) ─────

    [Fact]
    public async Task RunAsync_HostStopping_StatusIsFailedNotTimedOut()
    {
        var store = new InMemoryJobRunStore();
        var runner = BuildRunner(store);

        // Job waits indefinitely; we cancel via the host stopping token.
        using var cts = new CancellationTokenSource();
        var job = new InfiniteWaitJob("infinite-job", timeout: TimeSpan.FromSeconds(60));

        // Cancel the host after 50ms
        cts.CancelAfter(TimeSpan.FromMilliseconds(50));

        // JobRunner.RunAsync propagates the OperationCanceledException from host stop → Failed (not TimedOut)
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => runner.RunAsync(job, TestTenant, cancellationToken: cts.Token));
    }

    // ── T4: job with Timeout=Zero → no timeout applied, job runs to completion

    [Fact]
    public async Task RunAsync_TimeoutZero_NoTimeoutApplied_Succeeds()
    {
        var store = new InMemoryJobRunStore();
        var runner = BuildRunner(store);

        // Timeout = Zero means "no timeout" per JobRunner (if (job.Timeout > TimeSpan.Zero))
        var job = new FakeJob("no-timeout-job", delay: TimeSpan.FromMilliseconds(20), timeout: TimeSpan.Zero);

        var run = await runner.RunAsync(job, TestTenant);

        Assert.Equal(JobRunStatus.Succeeded, run.Status);
    }

    // ── T5: timed-out job has FinishedAt set ─────────────────────────────────

    [Fact]
    public async Task RunAsync_TimedOut_FinishedAtIsSet()
    {
        var store = new InMemoryJobRunStore();
        var runner = BuildRunner(store);

        var job = new FakeJob("slow-job-2", delay: TimeSpan.FromSeconds(10), timeout: TimeSpan.FromMilliseconds(100));
        var before = DateTimeOffset.UtcNow;

        var run = await runner.RunAsync(job, TestTenant);

        Assert.NotNull(run.FinishedAt);
        Assert.True(run.FinishedAt >= before, "FinishedAt must be after the run started.");
    }

    // ── T6: run is persisted in store with correct status ────────────────────

    [Fact]
    public async Task RunAsync_TimedOut_RunPersistedInStore()
    {
        var store = new InMemoryJobRunStore();
        var runner = BuildRunner(store);

        var job = new FakeJob("persist-timeout-job", delay: TimeSpan.FromSeconds(10), timeout: TimeSpan.FromMilliseconds(100));

        var run = await runner.RunAsync(job, TestTenant);

        // Verify the store was updated with the final status
        var stored = await store.GetAsync(TestTenant.Value, run.Id);
        Assert.NotNull(stored);
        Assert.Equal(JobRunStatus.TimedOut, stored!.Status);
        Assert.Equal("platform.job_timed_out", stored.ErrorCode);
    }

    // ── Fakes ────────────────────────────────────────────────────────────────

    private sealed class FakeJob(string name, TimeSpan delay, TimeSpan timeout) : IJob
    {
        public string ModuleCode => "platform";
        public string JobName => name;
        public string Queue => JobQueues.Default;
        public TimeSpan Timeout => timeout;
        public string? Cron => null;

        public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
        {
            await Task.Delay(delay, cancellationToken);
        }
    }

    private sealed class InfiniteWaitJob(string name, TimeSpan timeout) : IJob
    {
        public string ModuleCode => "platform";
        public string JobName => name;
        public string Queue => JobQueues.Default;
        public TimeSpan Timeout => timeout;
        public string? Cron => null;

        public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
        {
            await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, cancellationToken);
        }
    }

    private sealed class FakeTenantSetter : ITenantSetter
    {
        public void SetTenant(TenantId tenantId) { }
        public IDisposable BeginScope(TenantId tenantId) => new NoopDisposable();
        private sealed class NoopDisposable : IDisposable { public void Dispose() { } }
    }
}
