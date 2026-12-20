using Construction.Contracts.Core.Domain;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Contracts.Domain.Tests;

public sealed class VariationOrderDomainTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly Guid ContractId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ProjectId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Submitter = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid Approver = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Addition_MustBePositive_And_Omission_MustBeNegative()
    {
        var ex1 = Assert.Throws<DomainRuleViolation>(() =>
            VariationOrder.Create(Guid.Empty, Tenant, "VO-001", ContractId, ProjectId,
                "Bad addition", null, VariationOrderType.Addition, -100m, "EGP", null, null, null, Submitter, Now.UtcDateTime));
        Assert.Equal("contracts.variation_amount_invalid", ex1.Code);

        var ex2 = Assert.Throws<DomainRuleViolation>(() =>
            VariationOrder.Create(Guid.Empty, Tenant, "VO-002", ContractId, ProjectId,
                "Bad omission", null, VariationOrderType.Omission, 100m, "EGP", null, null, null, Submitter, Now.UtcDateTime));
        Assert.Equal("contracts.variation_amount_invalid", ex2.Code);
    }

    [Fact]
    public void Draft_CanBeEdited_SubmittedAndApproved_AreImmutable_WithSoD()
    {
        var vo = VariationOrder.Create(Guid.Empty, Tenant, "VO-003", ContractId, ProjectId,
            "Extra foundation concrete", "Scope addition", VariationOrderType.Addition, 50_000m, "egp", 7, null, "RFI-12", Submitter, Now.UtcDateTime);

        Assert.Equal(VariationOrderStatus.Draft, vo.Status);
        Assert.Equal("EGP", vo.Currency);

        vo.UpdateDraft("Extra foundation concrete (rev 1)", null, null, 55_000m, 10, null, null, Submitter, Now.UtcDateTime);
        Assert.Equal(55_000m, vo.EstimatedAmount);
        Assert.Equal(10, vo.TimeImpactDays);

        vo.Submit(Submitter, Now);
        Assert.Equal(VariationOrderStatus.Submitted, vo.Status);

        var editAfterSubmit = Assert.Throws<DomainRuleViolation>(() =>
            vo.UpdateDraft("Tamper", null, null, 1m, null, null, null, Submitter, Now.UtcDateTime));
        Assert.Equal("contracts.variation_not_draft", editAfterSubmit.Code);

        var selfApprove = Assert.Throws<DomainRuleViolation>(() =>
            vo.Approve(55_000m, "Self", Submitter, Now));
        Assert.Equal("contracts.variation_sod_violation", selfApprove.Code);

        vo.Approve(52_500m, "Agreed with consultant", Approver, Now.AddHours(1));
        Assert.Equal(VariationOrderStatus.Approved, vo.Status);
        Assert.Equal(52_500m, vo.ApprovedAmount);
        Assert.Equal(Approver, vo.DecidedBy);
    }

    [Fact]
    public void Reject_RequiresReason_AndEnforcesSoD()
    {
        var vo = VariationOrder.Create(Guid.Empty, Tenant, "VO-004", ContractId, ProjectId,
            "Omit garden wall", null, VariationOrderType.Omission, -12_000m, "EGP", null, null, null, Submitter, Now.UtcDateTime);
        vo.Submit(Submitter, Now);

        var emptyReason = Assert.Throws<DomainRuleViolation>(() =>
            vo.Reject("   ", Approver, Now.AddHours(1)));
        Assert.Equal("contracts.variation_reason_required", emptyReason.Code);

        var selfReject = Assert.Throws<DomainRuleViolation>(() =>
            vo.Reject("Nope", Submitter, Now.AddHours(1)));
        Assert.Equal("contracts.variation_sod_violation", selfReject.Code);

        vo.Reject("Outside approved scope", Approver, Now.AddHours(1));
        Assert.Equal(VariationOrderStatus.Rejected, vo.Status);
        Assert.Equal("Outside approved scope", vo.DecisionReason);
    }
}
