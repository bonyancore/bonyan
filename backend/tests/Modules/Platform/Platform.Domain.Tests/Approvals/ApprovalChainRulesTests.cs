using Construction.Platform.Contracts;
using Construction.Platform.Core.Domain.Approvals;
using Xunit;

namespace Construction.Platform.Domain.Tests.Approvals;

public sealed class ApprovalChainRulesTests
{
    [Fact]
    public void SelectApplicableSteps_orders_steps_and_uses_limit_amount_thresholds()
    {
        var steps = new[]
        {
            new ApprovalStepSpec(3, "user", [Guid.NewGuid()], 5_000m, ApprovalRuleModes.NOf, 2),
            new ApprovalStepSpec(1, "user", [Guid.NewGuid()], null, ApprovalRuleModes.Any),
            new ApprovalStepSpec(2, "user", [Guid.NewGuid()], 1_000m, ApprovalRuleModes.All)
        };

        var low = ApprovalChainRules.SelectApplicableSteps(steps, 999m);
        var boundary = ApprovalChainRules.SelectApplicableSteps(steps, 1_000m);
        var high = ApprovalChainRules.SelectApplicableSteps(steps, 5_000m);

        Assert.Equal([1], low.Select(step => step.Order));
        Assert.Equal([1, 2], boundary.Select(step => step.Order));
        Assert.Equal([1, 2, 3], high.Select(step => step.Order));
    }

    [Theory]
    [InlineData("any", null, 3, 1)]
    [InlineData("all", null, 3, 3)]
    [InlineData("n_of", 2, 3, 2)]
    public void RequiredApprovals_matches_rule_mode(
        string ruleMode, int? nOf, int approverCount, int expected)
    {
        Assert.Equal(expected, ApprovalChainRules.RequiredApprovals(ruleMode, nOf, approverCount));
    }

    [Theory]
    [InlineData("any", null, 3, 0, false)]
    [InlineData("any", null, 3, 1, true)]
    [InlineData("all", null, 3, 2, false)]
    [InlineData("all", null, 3, 3, true)]
    [InlineData("n_of", 2, 3, 1, false)]
    [InlineData("n_of", 2, 3, 2, true)]
    public void IsStepComplete_uses_distinct_approval_count(
        string ruleMode, int? nOf, int approverCount, int approvals, bool expected)
    {
        Assert.Equal(expected, ApprovalChainRules.IsStepComplete(ruleMode, nOf, approverCount, approvals));
    }

    [Theory]
    [InlineData(null, "any")]
    [InlineData("", "any")]
    [InlineData("ANY", "any")]
    [InlineData("All", "all")]
    [InlineData("n_of", "n_of")]
    [InlineData("N_OF", "n_of")]
    [InlineData("n-of", "n_of")]
    public void NormalizeRuleMode_handles_case_and_aliases(string? input, string expected)
    {
        Assert.Equal(expected, ApprovalChainRules.NormalizeRuleMode(input));
        Assert.True(ApprovalChainRules.IsSupportedRuleMode(input));
    }

    [Fact]
    public void IsSupportedRuleMode_rejects_unknown_mode()
    {
        Assert.False(ApprovalChainRules.IsSupportedRuleMode("majority"));
    }

    [Fact]
    public void Self_approval_and_duplicate_vote_errors_have_arabic_and_english_messages()
    {
        foreach (var code in new[]
                 {
                     PlatformErrorCodes.ApprovalSelfApprovalDenied,
                     PlatformErrorCodes.ApprovalDuplicateVote
                 })
        {
            Assert.NotEqual(code, PlatformErrorCodes.English(code));
            Assert.NotEqual(code, PlatformErrorCodes.Arabic(code));
            Assert.Contains(
                PlatformErrorCodes.Arabic(code),
                character => character is >= '\u0600' and <= '\u06FF');
        }
    }
}
