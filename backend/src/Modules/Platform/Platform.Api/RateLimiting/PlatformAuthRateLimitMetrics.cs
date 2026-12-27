using System.Diagnostics.Metrics;

namespace Construction.Platform.Api.RateLimiting;

/// <summary>
/// Metrics for PLT-233 bounded partition capacity and rejections.
/// </summary>
internal static class PlatformAuthRateLimitMetrics
{
    private static Meter Meter { get; } = new("Construction.Platform");

    private static Counter<long> Rejections { get; } =
        Meter.CreateCounter<long>("plt233_rate_limit_rejections_total");

    private static Counter<long> CapacityEvents { get; } =
        Meter.CreateCounter<long>("plt233_rate_limit_capacity_events_total");

    public static void RecordRejection(
        string endpoint,
        string partitionType,
        string rateLimitNamespace,
        string reason)
    {
        Rejections.Add(
            1,
            new KeyValuePair<string, object?>("endpoint", endpoint),
            new KeyValuePair<string, object?>("partition_type", partitionType),
            new KeyValuePair<string, object?>("namespace", rateLimitNamespace),
            new KeyValuePair<string, object?>("reason", reason));
    }

    public static void RecordCapacityEvent(
        string endpoint,
        string partitionType,
        string rateLimitNamespace,
        string level)
    {
        CapacityEvents.Add(
            1,
            new KeyValuePair<string, object?>("endpoint", endpoint),
            new KeyValuePair<string, object?>("partition_type", partitionType),
            new KeyValuePair<string, object?>("namespace", rateLimitNamespace),
            new KeyValuePair<string, object?>("level", level));
    }
}
