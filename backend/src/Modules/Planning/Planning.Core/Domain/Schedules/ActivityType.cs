namespace Construction.Planning.Core.Domain.Schedules;

public enum ActivityType
{
    Task,
    Milestone,
    Summary
}

public static class ActivityTypeNames
{
    public static string ToWireValue(this ActivityType value) => value switch
    {
        ActivityType.Task => "task",
        ActivityType.Milestone => "milestone",
        ActivityType.Summary => "summary",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static ActivityType Parse(string value) => value switch
    {
        "task" => ActivityType.Task,
        "milestone" => ActivityType.Milestone,
        "summary" => ActivityType.Summary,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown activity type.")
    };
}
