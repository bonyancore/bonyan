namespace Construction.Platform.Core.Domain.Approvals;

public static class ApprovalRuleModes
{
    public const string Any = "any";
    public const string All = "all";
    public const string NOf = "n_of";
}

/// <summary>
/// PLT-216a: deterministic multi-step chain rules. Steps are ordered; a step is part of the
/// chain only when its <c>limit_amount</c> is null or the request amount reaches the threshold.
/// Rule modes: <c>any</c> needs one approval, <c>all</c> needs every eligible approver, and
/// <c>n_of</c> needs the configured number of distinct approvers.
/// </summary>
public static class ApprovalChainRules
{
    public static string NormalizeRuleMode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return ApprovalRuleModes.Any;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            ApprovalRuleModes.All => ApprovalRuleModes.All,
            ApprovalRuleModes.NOf or "n-of" or "nof" => ApprovalRuleModes.NOf,
            _ => value.Trim().ToLowerInvariant()
        };
    }

    public static bool IsSupportedRuleMode(string? value) =>
        NormalizeRuleMode(value) is ApprovalRuleModes.Any or ApprovalRuleModes.All or ApprovalRuleModes.NOf;

    public static IReadOnlyList<ApprovalStepSpec> SelectApplicableSteps(
        IEnumerable<ApprovalStepSpec> steps,
        decimal amount)
    {
        ArgumentNullException.ThrowIfNull(steps);

        return steps
            .OrderBy(step => step.Order)
            .Where(step => step.LimitAmount is null || amount >= step.LimitAmount.Value)
            .ToArray();
    }

    public static int RequiredApprovals(string ruleMode, int? nOf, int approverCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(approverCount);

        return NormalizeRuleMode(ruleMode) switch
        {
            ApprovalRuleModes.All => approverCount,
            ApprovalRuleModes.NOf => nOf ?? 0,
            _ => 1
        };
    }

    public static bool IsStepComplete(
        string ruleMode,
        int? nOf,
        int approverCount,
        int distinctApprovals)
    {
        var required = RequiredApprovals(ruleMode, nOf, approverCount);
        return required > 0 && distinctApprovals >= required;
    }
}
