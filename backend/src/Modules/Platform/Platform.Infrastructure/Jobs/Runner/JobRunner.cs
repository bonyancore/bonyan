using Construction.Kernel;
using Construction.Platform.Infrastructure.Observability;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Domain.Jobs;

namespace Construction.Platform.Infrastructure.Jobs.Runner;

/// <summary>
/// Executes a single job for one tenant: schedule window → advisory lock → job_runs start → tenant
/// scope → timeout → finish. One window executes at most once per (tenant, job) (BR-PLT-140).
/// </summary>
public sealed class JobRunner
{
    private readonly IJobRunStore _runStore;
    private readonly IJobLock _jobLock;
    private readonly ITenantSetter _tenantSetter;
    private readonly ITenantJobEnablement _enablement;
    private readonly IClock _clock;
    private readonly IUserContextSetter? _userContextSetter;
    private readonly TimeProvider _timeProvider;

    public JobRunner(
        IJobRunStore runStore,
        IJobLock jobLock,
        ITenantSetter tenantSetter,
        ITenantJobEnablement enablement,
        IClock? clock = null,
        IUserContextSetter? userContextSetter = null,
        TimeProvider? timeProvider = null)
    {
        _runStore = runStore ?? throw new ArgumentNullException(nameof(runStore));
        _jobLock = jobLock ?? throw new ArgumentNullException(nameof(jobLock));
        _tenantSetter = tenantSetter ?? throw new ArgumentNullException(nameof(tenantSetter));
        _enablement = enablement ?? throw new ArgumentNullException(nameof(enablement));
        _clock = clock ?? new SystemClock();
        _userContextSetter = userContextSetter;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Runs a job because a scheduler tick decided one or more windows are due (including bounded
    /// catch-up after downtime or long runs per <see cref="IJob.CatchUpPolicy"/>). Returns <c>null</c>
    /// when no window is due in the tenant's time zone or every due window already ran.
    /// </summary>
    public async Task<JobRun?> TryRunScheduledAsync(
        IJob job,
        TenantId tenantId,
        string? timeZoneId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        EnsureTenant(tenantId);

        if (job.Cron is null)
        {
            return await RunAsync(job, tenantId, timeZoneId, cancellationToken).ConfigureAwait(false);
        }

        var schedule = CronSchedule.Parse(job.Cron);
        var now = _clock.UtcNow;
        var windows = await ResolveDueWindowsAsync(job, schedule, tenantId, timeZoneId, now, cancellationToken)
            .ConfigureAwait(false);

        if (windows.Count == 0)
        {
            return null;
        }

        JobRun? lastRun = null;
        foreach (var window in windows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var runKey = WindowKey(job, tenantId, window);
            if (await _runStore.ExistsForWindowAsync(tenantId.Value, job.JobName, runKey, cancellationToken)
                    .ConfigureAwait(false))
            {
                continue;
            }

            lastRun = await ExecuteAsync(job, tenantId, timeZoneId, runKey, JobRunTrigger.Schedule, cancellationToken)
                .ConfigureAwait(false);
        }

        return lastRun;
    }

    private async Task<IReadOnlyList<DateTimeOffset>> ResolveDueWindowsAsync(
        IJob job,
        CronSchedule schedule,
        TenantId tenantId,
        string? timeZoneId,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        if (job.CatchUpPolicy == JobCatchUpPolicy.SkipMissed)
        {
            return schedule.IsDue(nowUtc, timeZoneId)
                ? [schedule.WindowStart(nowUtc, timeZoneId)]
                : [];
        }

        var lastWindow = await _runStore
            .GetLastScheduledWindowAsync(tenantId.Value, job.JobName, cancellationToken)
            .ConfigureAwait(false);

        if (lastWindow is null)
        {
            return schedule.IsDue(nowUtc, timeZoneId)
                ? [schedule.WindowStart(nowUtc, timeZoneId)]
                : [];
        }

        var maxWindows = job.CatchUpPolicy == JobCatchUpPolicy.AllBounded
            ? Math.Max(1, job.MaxCatchUpWindows)
            : 1;

        return schedule.GetMissedOccurrences(lastWindow.Value, nowUtc, timeZoneId, maxWindows);
    }

    /// <summary>Runs a job immediately (manual trigger, retry or an on-demand job).</summary>
    public async Task<JobRun> RunAsync(
        IJob job,
        TenantId tenantId,
        string? timeZoneId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        EnsureTenant(tenantId);

        var runKey = $"{job.JobName}:{tenantId.Value:N}:once:{Guid.CreateVersion7():N}";
        var run = await ExecuteAsync(job, tenantId, timeZoneId, runKey, JobRunTrigger.Manual, cancellationToken)
            .ConfigureAwait(false);

        return run!;
    }

    private async Task<JobRun?> ExecuteAsync(
        IJob job,
        TenantId tenantId,
        string? timeZoneId,
        string runKey,
        string trigger,
        CancellationToken cancellationToken)
    {
        if (!JobQueues.IsKnown(job.Queue))
        {
            throw new InvalidOperationException($"Unknown job queue '{job.Queue}'.");
        }

        if (!_enablement.IsEnabled(tenantId.Value, job.JobName))
        {
            return await RecordSkippedAsync(
                job, tenantId, runKey, trigger, "platform.job_disabled", cancellationToken).ConfigureAwait(false);
        }

        await using var lease = await _jobLock.TryAcquireAsync(job.JobName, tenantId.Value, cancellationToken)
            .ConfigureAwait(false);

        if (lease is null)
        {
            return await RecordSkippedAsync(
                job, tenantId, runKey, trigger, "platform.job_overlap", cancellationToken).ConfigureAwait(false);
        }

        var run = NewRun(job, tenantId, runKey, trigger, JobRunStatus.Running);

        // The unique (tenant, job, run_key) index decides the race between two workers.
        if (!await _runStore.TryInsertAsync(run, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        using var tenantScope = _tenantSetter.BeginScope(tenantId);
        using var actorScope = _userContextSetter?.BeginSystemScope();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (job.Timeout > TimeSpan.Zero)
        {
            timeoutCts.CancelAfter(job.Timeout);
        }

        var context = new JobContext(tenantId, run.Id, _clock, timeZoneId);
        var startedAt = _timeProvider.GetTimestamp();

        try
        {
            await job.RunAsync(context, timeoutCts.Token).ConfigureAwait(false);
            run.Status = JobRunStatus.Succeeded;
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            run.Status = JobRunStatus.TimedOut;
            run.ErrorCode = "platform.job_timed_out";
        }
        catch (Exception)
        {
            run.Status = JobRunStatus.Failed;
            run.ErrorCode = "platform.job_failed";
            throw;
        }
        finally
        {
            run.FinishedAt = _clock.UtcNow;
            await _runStore.UpdateAsync(run, CancellationToken.None).ConfigureAwait(false);

            var status = run.Status switch
            {
                JobRunStatus.Succeeded => "succeeded",
                JobRunStatus.TimedOut => "timed_out",
                _ => "failed"
            };
            PlatformTelemetry.RecordJobResult(job.JobName, status, _timeProvider.GetElapsedTime(startedAt));
        }

        return run;
    }

    private async Task<JobRun> RecordSkippedAsync(
        IJob job,
        TenantId tenantId,
        string runKey,
        string trigger,
        string errorCode,
        CancellationToken cancellationToken)
    {
        // A skipped run must not collide with the real window row, so it carries its own suffix.
        var skipped = NewRun(
            job,
            tenantId,
            $"{runKey}:skipped:{Guid.CreateVersion7():N}",
            trigger,
            JobRunStatus.Skipped,
            errorCode);
        skipped.FinishedAt = _clock.UtcNow;
        await _runStore.TryInsertAsync(skipped, cancellationToken).ConfigureAwait(false);
        PlatformTelemetry.RecordJobResult(job.JobName, JobRunStatus.Skipped, TimeSpan.Zero);
        return skipped;
    }

    private static string WindowKey(IJob job, TenantId tenantId, DateTimeOffset windowStart) =>
        $"{job.JobName}:{tenantId.Value:N}:{windowStart:yyyyMMddTHHmm}";

    private static void EnsureTenant(TenantId tenantId)
    {
        if (tenantId.Value == Guid.Empty)
        {
            throw new InvalidOperationException("Job requires a non-empty tenant context (fail closed).");
        }
    }

    private JobRun NewRun(
        IJob job,
        TenantId tenantId,
        string runKey,
        string trigger,
        string status,
        string? errorCode = null) => new()
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId.Value,
            Job = job.JobName,
            RunKey = runKey,
            Trigger = trigger,
            Queue = job.Queue,
            StartedAt = _clock.UtcNow,
            Status = status,
            ErrorCode = errorCode,
            Attempts = 1
        };
}
