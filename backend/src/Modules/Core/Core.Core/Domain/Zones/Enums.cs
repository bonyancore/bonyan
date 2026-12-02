namespace Construction.Core.Core.Domain.Zones;

public enum ZoneStatus
{
    Active,
    Archived
}

public enum ZoneType
{
    Phase,
    Building,
    Floor,
    Area,
    Unit,
    External
}

public static class ZoneEnumExtensions
{
    public static string ToDbValue(this ZoneStatus status) => status switch
    {
        ZoneStatus.Active   => "active",
        ZoneStatus.Archived => "archived",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };

    public static ZoneStatus ParseZoneStatus(string value) => value switch
    {
        "active"   => ZoneStatus.Active,
        "archived" => ZoneStatus.Archived,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, $"Unknown ZoneStatus: {value}")
    };

    public static string ToDbValue(this ZoneType type) => type switch
    {
        ZoneType.Phase    => "phase",
        ZoneType.Building => "building",
        ZoneType.Floor    => "floor",
        ZoneType.Area     => "area",
        ZoneType.Unit     => "unit",
        ZoneType.External => "external",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    public static ZoneType ParseZoneType(string value) => value switch
    {
        "phase"    => ZoneType.Phase,
        "building" => ZoneType.Building,
        "floor"    => ZoneType.Floor,
        "area"     => ZoneType.Area,
        "unit"     => ZoneType.Unit,
        "external" => ZoneType.External,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, $"Unknown ZoneType: {value}")
    };
}
