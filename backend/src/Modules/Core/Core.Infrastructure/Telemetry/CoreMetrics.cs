using System.Diagnostics.Metrics;

namespace Construction.Core.Infrastructure.Telemetry;

/// <summary>
/// Counters for the Core module. The meter name is stable and is what a collector subscribes to,
/// so it must not be renamed without updating the collector configuration.
/// </summary>
internal static class CoreMetrics
{
    public const string MeterName = "Construction.Core";

    private static readonly Meter Meter = new(MeterName, "1.0.0");

    /// <summary>Units created, tagged by dimension.</summary>
    public static readonly Counter<long> UnitsCreated =
        Meter.CreateCounter<long>("core.units.created", unit: "{unit}");

    /// <summary>Units retired or restored, tagged by the resulting active state.</summary>
    public static readonly Counter<long> UnitActiveStateChanges =
        Meter.CreateCounter<long>("core.units.active_state_changes", unit: "{change}");

    /// <summary>Retirements refused because a work package still references the unit.</summary>
    public static readonly Counter<long> UnitRetireRefusedInUse =
        Meter.CreateCounter<long>("core.units.retire_refused_in_use", unit: "{refusal}");

    /// <summary>Unit conversions added, tagged by kind.</summary>
    public static readonly Counter<long> UnitConversionsAdded =
        Meter.CreateCounter<long>("core.unit_conversions.added", unit: "{conversion}");

    /// <summary>Conversion attempts that failed, tagged by error code.</summary>
    public static readonly Counter<long> UnitConversionsFailed =
        Meter.CreateCounter<long>("core.unit_conversions.failed", unit: "{failure}");
}
