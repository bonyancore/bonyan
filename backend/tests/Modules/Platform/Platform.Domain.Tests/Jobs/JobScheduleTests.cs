using System.Globalization;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Domain.Jobs;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Xunit;

namespace Construction.Platform.Domain.Tests.Jobs;

/// <summary>
/// PLT-212 / PLT-231 / PLT-235 schedule semantics: full 5-field Cronos support in tenant time zones,
/// bounded missed-window catch-up, and once-per-window idempotency (BR-PLT-140).
/// </summary>
public sealed class JobScheduleTests
{
    private const string Riyadh = "Asia/Riyadh";

    private sealed class MutableClock(DateTimeOffset start) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = start;
    }

    private sealed class FixedCronJob : IJob
    {
        public string ModuleCode => "platform";
        public string JobName => "platform.scheduled";
        public string Queue => JobQueues.Default;
        public TimeSpan Timeout => TimeSpan.FromSeconds(5);
        public string? Cron { get; init; } = "0 3 * * *";
        public JobCatchUpPolicy CatchUpPolicy { get; init; } = JobCatchUpPolicy.LatestMissed;
        public int MaxCatchUpWindows { get; init; } = 5;
        public int Runs { get; private set; }

        public Task RunAsync(JobContext context, CancellationToken cancellationToken)
        {
            Runs++;
            return Task.CompletedTask;
        }
    }

    private static (JobRunner Runner, InMemoryJobRunStore Store, MutableClock Clock) CreateSut(
        DateTimeOffset now)
    {
        var store = new InMemoryJobRunStore();
        var clock = new MutableClock(now);
        var runner = new JobRunner(
            store,
            new InMemoryJobLock(),
            new AsyncLocalTenantContext(),
            new DictionaryTenantJobEnablement(),
            clock);
        return (runner, store, clock);
    }

    [Theory]
    [InlineData("0 3 * *")]        // four fields
    [InlineData("60 3 * * *")]     // minute out of range
    [InlineData("0 24 * * *")]     // hour out of range
    [InlineData("not a cron")]     // garbage
    [InlineData("")]
    public void Parse_InvalidExpressions_ThrowNotSupported(string expression)
    {
        Assert.Throws<NotSupportedException>(() => CronSchedule.Parse(expression));
        Assert.Throws<NotSupportedException>(() => CronSchedule.Parse(null));
    }

    [Theory]
    [InlineData("* * * * *")]      // ImportParse, NotificationDispatch, TaskSnoozeRelease, CashForecastDirtyRefresh
    [InlineData("0 * * * *")]      // IdempotencyPurge, PlanningDailyReportLock
    [InlineData("*/15 * * * *")]   // CoreReadinessRefresh
    [InlineData("0 7 1 11 *")]     // CoreFiscalYearReminder
    [InlineData("0 2 * * *")]      // ImportPurge
    [InlineData("30 2 * * *")]     // CoreDuplicateScan
    [InlineData("0 3 * * *")]      // AuditChainVerify, DeadLetterPurge, PlatformHeartbeat
    [InlineData("30 3 * * *")]     // ProcessedEventsPurge
    [InlineData("0 5 * * *")]      // ExceptionEvaluation
    [InlineData("0 6 * * *")]      // GuaranteeExpiryScan, CorePartyQualificationExpiry, CashForecastRefresh
    [InlineData("0 7 * * *")]      // CoreFxStaleCheck, NotificationDigest
    [InlineData("0 23 * * *")]     // PlanningProgressSnapshot
    [InlineData("0 3 * * 1")]      // weekly
    [InlineData("45 6 * * *")]     // daily custom
    public void Parse_AcceptsAllRegisteredAndStandardCronExpressions(string expression)
    {
        var schedule = CronSchedule.Parse(expression);
        Assert.Equal(expression, schedule.Expression);
        Assert.NotNull(schedule.GetNextOccurrence(Instant("2026-11-01T00:00:00Z"), "UTC"));
    }

    [Fact]
    public void IsDue_UsesTheTenantTimeZone()
    {
        var schedule = CronSchedule.Parse("0 3 * * *");

        Assert.True(schedule.IsDue(Instant("2026-11-01T00:00:00Z"), Riyadh));
        Assert.False(schedule.IsDue(Instant("2026-11-01T00:30:00Z"), Riyadh));
        Assert.True(schedule.IsDue(Instant("2026-11-01T03:00:00Z"), "UTC"));
        Assert.False(schedule.IsDue(Instant("2026-11-01T00:00:00Z"), "UTC"));
    }

    [Fact]
    public void IsDue_SupportsEveryMinuteAndStepExpressions()
    {
        var every15 = CronSchedule.Parse("*/15 * * * *");
        Assert.True(every15.IsDue(Instant("2026-11-01T10:15:00Z"), "UTC"));
        Assert.False(every15.IsDue(Instant("2026-11-01T10:16:00Z"), "UTC"));

        var yearly = CronSchedule.Parse("0 7 1 11 *");
        Assert.True(yearly.IsDue(Instant("2026-11-01T07:00:00Z"), "UTC"));
        Assert.False(yearly.IsDue(Instant("2026-11-02T07:00:00Z"), "UTC"));
    }

    [Fact]
    public void WindowStart_IsTheLocalWindowInUtc()
    {
        var schedule = CronSchedule.Parse("0 3 * * *");
        var window = schedule.WindowStart(Instant("2026-11-01T00:02:00Z"), Riyadh);
        Assert.Equal(Instant("2026-11-01T00:00:00Z"), window);
    }

    [Fact]
    public async Task ScheduledJob_DoesNotRunOutsideItsMinute_OnFirstBoot()
    {
        var (runner, store, _) = CreateSut(Instant("2026-11-01T00:30:00Z"));
        var job = new FixedCronJob();

        var run = await runner.TryRunScheduledAsync(job, new TenantId(Guid.CreateVersion7()), Riyadh);

        Assert.Null(run);
        Assert.Equal(0, job.Runs);
        Assert.Empty(store.ListAll());
    }

    [Fact]
    public async Task ScheduledJob_RunsOncePerWindow()
    {
        var (runner, store, clock) = CreateSut(Instant("2026-11-01T00:00:00Z"));
        var job = new FixedCronJob();
        var tenant = new TenantId(Guid.CreateVersion7());

        var first = await runner.TryRunScheduledAsync(job, tenant, Riyadh);
        clock.UtcNow = Instant("2026-11-01T00:00:30Z");
        var second = await runner.TryRunScheduledAsync(job, tenant, Riyadh);

        Assert.NotNull(first);
        Assert.Equal(JobRunStatus.Succeeded, first!.Status);
        Assert.Null(second);
        Assert.Equal(1, job.Runs);
        Assert.Single(store.ListAll());
    }

    [Fact]
    public async Task ScheduledJob_CatchesUpLatestMissedWindow_AfterDowntime()
    {
        var (runner, store, clock) = CreateSut(Instant("2026-11-01T00:00:00Z"));
        var job = new FixedCronJob
        {
            Cron = "*/15 * * * *",
            CatchUpPolicy = JobCatchUpPolicy.LatestMissed
        };
        var tenant = new TenantId(Guid.CreateVersion7());

        Assert.NotNull(await runner.TryRunScheduledAsync(job, tenant, "UTC"));
        Assert.Equal(1, job.Runs);

        // Simulate 40 minutes of downtime (missed 00:15 and 00:30). Current minute 00:40 is not directly due.
        clock.UtcNow = Instant("2026-11-01T00:40:00Z");
        var caughtUp = await runner.TryRunScheduledAsync(job, tenant, "UTC");

        Assert.NotNull(caughtUp);
        Assert.Equal(2, job.Runs);
        Assert.Equal(2, store.ListAll().Count);

        // Repeating at 00:41 must NOT re-run 00:30.
        clock.UtcNow = Instant("2026-11-01T00:41:00Z");
        Assert.Null(await runner.TryRunScheduledAsync(job, tenant, "UTC"));
        Assert.Equal(2, job.Runs);
    }

    [Fact]
    public async Task ScheduledJob_AllBounded_ReplaysMissedWindowsChronologicallyUpToCap()
    {
        var (runner, store, clock) = CreateSut(Instant("2026-11-01T00:00:00Z"));
        var job = new FixedCronJob
        {
            Cron = "0 * * * *",
            CatchUpPolicy = JobCatchUpPolicy.AllBounded,
            MaxCatchUpWindows = 3
        };
        var tenant = new TenantId(Guid.CreateVersion7());

        Assert.NotNull(await runner.TryRunScheduledAsync(job, tenant, "UTC"));
        Assert.Equal(1, job.Runs);

        // Simulate 5-hour outage -> missed 01:00, 02:00, 03:00, 04:00, 05:00; cap = 3 => 03:00, 04:00, 05:00.
        clock.UtcNow = Instant("2026-11-01T05:10:00Z");
        var run = await runner.TryRunScheduledAsync(job, tenant, "UTC");

        Assert.NotNull(run);
        Assert.Equal(4, job.Runs);
        Assert.Equal(4, store.ListAll().Count);
    }

    private static DateTimeOffset Instant(string iso) =>
        DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
