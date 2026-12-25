using Construction.Kernel;
using Construction.Kernel.Tenancy;

namespace Construction.Platform.Contracts.Jobs;

public sealed record JobContext(
    TenantId TenantId,
    Guid RunId,
    IClock Clock,
    string? TimeZoneId = null);

/// <summary>
/// Controls how the scheduler handles windows missed while the worker was busy or down (PLT-212 / PLT-235).
/// </summary>
public enum JobCatchUpPolicy
{
    /// <summary>Run only the most recent missed window (prevents flooding for high-frequency jobs).</summary>
    LatestMissed = 0,

    /// <summary>Run missed windows chronologically up to <see cref="IJob.MaxCatchUpWindows"/>.</summary>
    AllBounded = 1,

    /// <summary>Skip missed windows and wait for the next due instant.</summary>
    SkipMissed = 2
}

/// <summary>
/// Background job registered by a module. Runs under a tenant context with a hard timeout.
/// </summary>
public interface IJob
{
    string ModuleCode { get; }
    string JobName { get; }
    string Queue { get; }
    TimeSpan Timeout { get; }

    /// <summary>Optional cron (5-field) evaluated in the tenant's timezone. Null = on-demand / loop-driven only.</summary>
    string? Cron { get; }

    /// <summary>How missed windows are handled after downtime or long-running jobs.</summary>
    JobCatchUpPolicy CatchUpPolicy => JobCatchUpPolicy.LatestMissed;

    /// <summary>Maximum missed windows replayed per tick when <see cref="CatchUpPolicy"/> is <see cref="JobCatchUpPolicy.AllBounded"/>.</summary>
    int MaxCatchUpWindows => 5;

    Task RunAsync(JobContext context, CancellationToken cancellationToken);
}
