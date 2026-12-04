namespace Construction.Cost.Core.Domain.Periods;

/// <summary>
/// Period lifecycle for this release (spec 08 §5.4, decision D-205-1): <c>open → closed</c>, and a
/// closed period can be <c>reopened</c>. The spec's accrual-review and forecast sign-off states are
/// deliberately out of scope.
/// </summary>
public enum CostPeriodStatus
{
    Open,
    Closed,
    Reopened
}

public static class CostPeriodStatusNames
{
    public static string ToWireName(this CostPeriodStatus status) => status switch
    {
        CostPeriodStatus.Open => "open",
        CostPeriodStatus.Closed => "closed",
        CostPeriodStatus.Reopened => "reopened",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };

    public static CostPeriodStatus Parse(string value) => (value ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "open" => CostPeriodStatus.Open,
        "closed" => CostPeriodStatus.Closed,
        "reopened" => CostPeriodStatus.Reopened,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown period status.")
    };
}

/// <summary>
/// What a tenant does with a posting that arrives after its period closed (spec 08 §5.4).
/// <c>roll_forward</c> posts it in the earliest open period and keeps the original date;
/// <c>suspend</c> parks it for a human instead of guessing.
/// </summary>
public enum LatePostingPolicy
{
    RollForward,
    Suspend
}

public static class LatePostingPolicyNames
{
    public static string ToWireName(this LatePostingPolicy policy) => policy switch
    {
        LatePostingPolicy.RollForward => "roll_forward",
        LatePostingPolicy.Suspend => "suspend",
        _ => throw new ArgumentOutOfRangeException(nameof(policy), policy, null)
    };

    public static LatePostingPolicy Parse(string value) => (value ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "roll_forward" => LatePostingPolicy.RollForward,
        "suspend" => LatePostingPolicy.Suspend,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown late posting policy.")
    };
}
