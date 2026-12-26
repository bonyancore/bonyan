using System.Diagnostics;
using System.Diagnostics.Metrics;
using Construction.Platform.Infrastructure.Jobs.Outbox;

namespace Construction.Platform.Infrastructure.Observability;

/// <summary>
/// Platform-wide OpenTelemetry activity source and metrics. Instruments are standards based
/// (System.Diagnostics.ActivitySource / Meter) and are exported only when the host registers
/// an exporter (see the OTLP configuration in each host).
/// </summary>
public static class PlatformTelemetry
{
    public const string ActivitySourceName = "Construction.Platform";
    public const string MeterName = "Construction.Platform";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName, "1.0.0");

    private static readonly Meter Meter = new(MeterName, "1.0.0");

    public static readonly Counter<long> JobExecutionsTotal =
        Meter.CreateCounter<long>(
            "job_executions_total",
            unit: "{execution}",
            description: "Job executions by job name and status.");

    public static readonly Histogram<double> JobExecutionDurationSeconds =
        Meter.CreateHistogram<double>(
            "job_execution_duration_seconds",
            unit: "s",
            description: "Job execution duration by job name and status.");

    public static readonly Counter<long> JobFailuresTotal =
        Meter.CreateCounter<long>(
            "job_failures_total",
            unit: "{failure}",
            description: "Failed or timed-out job executions by job name and status.");

    private static double _outboxLagSeconds;
    private static long _outboxDeadCount;

    public static readonly ObservableGauge<double> OutboxLagSeconds =
        Meter.CreateObservableGauge(
            "outbox_lag_seconds",
            () => Volatile.Read(ref _outboxLagSeconds),
            unit: "s",
            description: "Age in seconds of the oldest pending outbox message.");

    public static readonly ObservableGauge<long> OutboxDeadCount =
        Meter.CreateObservableGauge(
            "outbox_dead_count",
            () => Volatile.Read(ref _outboxDeadCount),
            description: "Number of outbox messages in dead-letter state.");

    /// <summary>Updates the outbox gauges from the latest repository snapshot.</summary>
    public static void RecordOutboxMetrics(OutboxMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        Volatile.Write(ref _outboxLagSeconds, Math.Max(0, metrics.LagSeconds));
        Volatile.Write(ref _outboxDeadCount, Math.Max(0, metrics.DeadCount));
    }

    /// <summary>Records one job execution (count, duration and failure counter).</summary>
    public static void RecordJobResult(string jobName, string status, TimeSpan duration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ArgumentException.ThrowIfNullOrWhiteSpace(status);

        var tags = new TagList
        {
            { "job", jobName },
            { "status", status }
        };

        JobExecutionsTotal.Add(1, tags);
        JobExecutionDurationSeconds.Record(duration.TotalSeconds, tags);

        if (status is "failed" or "timed_out")
        {
            JobFailuresTotal.Add(1, tags);
        }
    }
}
