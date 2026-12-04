namespace Construction.Cost.Core.Domain.Budgets;

/// <summary>
/// Budget lifecycle (spec 08 §5.1): <c>draft → submitted → approved | rejected | cancelled</c>,
/// and an approved version becomes <c>superseded</c> when a newer version is approved.
/// <c>rejected</c>, <c>cancelled</c> and <c>superseded</c> are terminal.
/// </summary>
public enum BudgetStatus
{
    Draft,
    Submitted,
    Approved,
    Rejected,
    Superseded,
    Cancelled
}

public static class BudgetStatusNames
{
    public static string ToWireName(this BudgetStatus status) => status switch
    {
        BudgetStatus.Draft => "draft",
        BudgetStatus.Submitted => "submitted",
        BudgetStatus.Approved => "approved",
        BudgetStatus.Rejected => "rejected",
        BudgetStatus.Superseded => "superseded",
        BudgetStatus.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };
}

/// <summary>
/// How a line's work package and cost code were established. Until the Core catalogue is
/// queryable (Round 3) lines are <c>unverified</c> and submission is blocked unless the
/// tenant turns the gate off (plan §2.2, decision D-201-3).
/// </summary>
public enum BudgetReferenceStatus
{
    Unverified,
    Verified
}
