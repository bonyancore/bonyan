using System.Diagnostics.Metrics;

namespace Construction.Core.Infrastructure.Telemetry;

/// <summary>
/// Counters for the cost code directory. The meter name is shared with the rest of the Core module
/// so a collector subscribes once.
/// </summary>
internal static class CostCodeMetrics
{
    private const string MeterName = "Construction.Core";

    private static readonly Meter Meter = new(MeterName, "1.0.0");

    /// <summary>Cost codes created, tagged by level.</summary>
    public static readonly Counter<long> CostCodesCreated =
        Meter.CreateCounter<long>("core.cost_codes.created", unit: "{cost_code}");

    /// <summary>Cost codes retired or restored, tagged by the resulting active state.</summary>
    public static readonly Counter<long> CostCodeActiveStateChanges =
        Meter.CreateCounter<long>("core.cost_codes.active_state_changes", unit: "{change}");

    /// <summary>Directory lookups that rejected a code, tagged by outcome.</summary>
    public static readonly Counter<long> CostCodeDirectoryRejections =
        Meter.CreateCounter<long>("core.cost_codes.directory_rejections", unit: "{rejection}");
}
