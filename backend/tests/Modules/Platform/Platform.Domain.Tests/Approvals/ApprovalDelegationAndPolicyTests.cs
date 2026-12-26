using Construction.Kernel;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Domain.Approvals;
using Construction.Platform.Infrastructure.Approvals;
using Xunit;

namespace Construction.Platform.Domain.Tests.Approvals;

public sealed class ApprovalDelegationAndPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Delegation_is_active_only_inside_its_window_and_scope()
    {
        var delegator = Guid.CreateVersion7();
        var delegateId = Guid.CreateVersion7();
        var delegation = ApprovalDelegation.Create(
            Guid.CreateVersion7(), Guid.CreateVersion7(), delegator, delegateId,
            Now.AddHours(-1), Now.AddHours(2), "Procurement", Now);

        Assert.Equal("procurement", delegation.Scope);
        Assert.True(delegation.IsActiveAt(Now));
        Assert.True(delegation.IsActiveAt(Now.AddHours(2)));
        Assert.False(delegation.IsActiveAt(Now.AddHours(2).AddSeconds(1)));
        Assert.False(delegation.IsActiveAt(Now.AddHours(-1).AddSeconds(-1)));
        Assert.True(delegation.MatchesRecordType("procurement.purchase_order"));
        Assert.False(delegation.MatchesRecordType("contracts.variation"));
    }

    [Fact]
    public void Delegation_rejects_self_delegation_and_invalid_windows()
    {
        var user = Guid.CreateVersion7();
        Assert.Throws<DomainRuleViolation>(() => ApprovalDelegation.Create(
            Guid.CreateVersion7(), Guid.CreateVersion7(), user, user, Now, null, null, Now));

        Assert.Throws<DomainRuleViolation>(() => ApprovalDelegation.Create(
            Guid.CreateVersion7(), Guid.CreateVersion7(), user, Guid.CreateVersion7(),
            Now, Now, null, Now));
    }

    [Fact]
    public void Revoked_delegation_is_inactive_and_cannot_be_revoked_twice()
    {
        var delegation = ApprovalDelegation.Create(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            Now.AddHours(-1), Now.AddHours(2), null, Now);

        delegation.Revoke(Guid.CreateVersion7(), Now);
        Assert.False(delegation.IsActiveAt(Now));
        Assert.Throws<DomainRuleViolation>(() => delegation.Revoke(Guid.CreateVersion7(), Now.AddMinutes(1)));
    }

    [Fact]
    public void Applicable_steps_keep_order_and_rule_modes_for_the_full_chain()
    {
        var steps = new[]
        {
            new ApprovalStepSpec(1, "role", [], null, ApprovalRuleModes.Any),
            new ApprovalStepSpec(2, "role", [], 1_000m, ApprovalRuleModes.All),
            new ApprovalStepSpec(3, "role", [], 5_000m, ApprovalRuleModes.NOf, 2),
            new ApprovalStepSpec(4, "role", [], 50_000m, ApprovalRuleModes.Any)
        };

        var selected = ApprovalChainRules.SelectApplicableSteps(steps, 5_000m);
        Assert.Equal([1, 2, 3], selected.Select(step => step.Order));
        Assert.Equal(
            [ApprovalRuleModes.Any, ApprovalRuleModes.All, ApprovalRuleModes.NOf],
            selected.Select(step => step.RuleMode));
        Assert.Equal(2, selected[2].NOf);
        Assert.Equal(2, ApprovalChainRules.RequiredApprovals(ApprovalRuleModes.NOf, 2, 3));
        Assert.True(ApprovalChainRules.IsStepComplete(ApprovalRuleModes.NOf, 2, 3, 2));
    }

    [Fact]
    public void New_approval_error_codes_have_bilingual_messages()
    {
        var codes = new[]
        {
            PlatformErrorCodes.ApprovalActionReasonRequired,
            PlatformErrorCodes.ApprovalDelegationNotFound,
            PlatformErrorCodes.ApprovalDelegationInvalid,
            PlatformErrorCodes.ApprovalNotAllowed,
            PlatformErrorCodes.ApprovalInvalidState
        };

        foreach (var code in codes)
        {
            Assert.True(PlatformErrorCodes.Messages.ContainsKey(code), $"Missing messages for {code}");
            Assert.False(string.IsNullOrWhiteSpace(PlatformErrorCodes.English(code)));
            Assert.False(string.IsNullOrWhiteSpace(PlatformErrorCodes.Arabic(code)));
            Assert.NotEqual(PlatformErrorCodes.English(code), PlatformErrorCodes.Arabic(code));
        }
    }

    [Fact]
    public void Overdue_event_factory_normalizes_record_number_and_currency()
    {
        var instanceId = Guid.CreateVersion7();
        var stepId = Guid.CreateVersion7();
        var recordId = Guid.CreateVersion7();
        var approver = Guid.CreateVersion7();
        var payload = ApprovalOverdueEventV1.Create(
            instanceId, ApprovalOverdueEventV1.ReminderKind, stepId, 2, "procurement.purchase_order",
            recordId, null, 1000m, "egp", 48, [approver]);

        Assert.Equal(instanceId, payload.Id);
        Assert.Equal(recordId.ToString(), payload.RecordNumber);
        Assert.Equal("EGP", payload.Currency);
        Assert.Equal(48, payload.OverdueHours);
        Assert.Equal([approver], payload.ApproverIds);
    }
}
