namespace Construction.Planning.Core.Domain.Schedules;

public enum DependencyType
{
    FinishToStart,
    StartToStart,
    FinishToFinish,
    StartToFinish
}

public static class DependencyTypeNames
{
    public static string ToWireValue(this DependencyType value) => value switch
    {
        DependencyType.FinishToStart => "fs",
        DependencyType.StartToStart => "ss",
        DependencyType.FinishToFinish => "ff",
        DependencyType.StartToFinish => "sf",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static DependencyType Parse(string value) => value switch
    {
        "fs" => DependencyType.FinishToStart,
        "ss" => DependencyType.StartToStart,
        "ff" => DependencyType.FinishToFinish,
        "sf" => DependencyType.StartToFinish,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown dependency type.")
    };
}
