using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Core.Domain.Calculation;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Contracts.Domain.Tests;

public sealed class RetentionCalculatorAndReleaseTests
{
    private static readonly TenantId TenantA = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly Guid ActorA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ActorB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void G7_PreliminaryHandover_ZeroCriticalPunch_ComputesExactReleasableAndScale0Rounded()
    {
        var versionId = Guid.NewGuid();
        var rule = ContractRetentionReleaseRule.Create(
            TenantA,
            versionId,
            RetentionReleaseStage.PreliminaryHandover,
            50m,
            requiresNoOpenCriticalPunch: true,
            dlpMonthsAfter: null,
            ActorA,
            Now).Value;

        var fact = CloseoutGateFact.CreateFromHandover(
            TenantA,
            Guid.NewGuid(),
            CloseoutHandoverType.Preliminary,
            Guid.NewGuid(),
            new DateOnly(2026, 12, 1),
            openCriticalPunchCount: 0,
            openPunchCount: 0,
            Now,
            Guid.NewGuid());

        var facts = new Dictionary<CloseoutHandoverType, CloseoutGateFact>
        {
            [CloseoutHandoverType.Preliminary] = fact
        };

        var gate = RetentionCalculator.EvaluateGate(rule, facts, new DateOnly(2026, 12, 17));
        Assert.True(gate.GateMet);

        var exact = RetentionCalculator.ComputeStageReleasable(612_275m, 50m, 0m, 612_275m, roundingScale: 2);
        var scale0 = RetentionCalculator.ComputeStageReleasable(612_275m, 50m, 0m, 612_275m, roundingScale: 0);

        Assert.Equal(306_137.50m, exact);
        Assert.Equal(306_138m, scale0);
    }

    [Fact]
    public void G7_PreliminaryHandover_TwoCriticalPunches_BlocksGate()
    {
        var rule = ContractRetentionReleaseRule.Create(
            TenantA,
            Guid.NewGuid(),
            RetentionReleaseStage.PreliminaryHandover,
            50m,
            requiresNoOpenCriticalPunch: true,
            dlpMonthsAfter: null,
            ActorA,
            Now).Value;

        var fact = CloseoutGateFact.CreateFromHandover(
            TenantA,
            Guid.NewGuid(),
            CloseoutHandoverType.Preliminary,
            Guid.NewGuid(),
            new DateOnly(2026, 12, 1),
            openCriticalPunchCount: 2,
            openPunchCount: 5,
            Now,
            Guid.NewGuid());

        var facts = new Dictionary<CloseoutHandoverType, CloseoutGateFact>
        {
            [CloseoutHandoverType.Preliminary] = fact
        };

        var gate = RetentionCalculator.EvaluateGate(rule, facts, new DateOnly(2026, 12, 17));
        Assert.False(gate.GateMet);
        Assert.Equal(2, gate.OpenCriticalPunch);
    }

    [Fact]
    public void AfterDlpGate_EnforcesFinalHandoverPlusDlpMonths()
    {
        var rule = ContractRetentionReleaseRule.Create(
            TenantA,
            Guid.NewGuid(),
            RetentionReleaseStage.AfterDlp,
            50m,
            requiresNoOpenCriticalPunch: true,
            dlpMonthsAfter: 12,
            ActorA,
            Now).Value;

        var fact = CloseoutGateFact.CreateFromHandover(
            TenantA,
            Guid.NewGuid(),
            CloseoutHandoverType.Final,
            Guid.NewGuid(),
            new DateOnly(2026, 1, 15),
            openCriticalPunchCount: 0,
            openPunchCount: 0,
            Now,
            Guid.NewGuid());

        var facts = new Dictionary<CloseoutHandoverType, CloseoutGateFact>
        {
            [CloseoutHandoverType.Final] = fact
        };

        var before = RetentionCalculator.EvaluateGate(rule, facts, new DateOnly(2027, 1, 14));
        Assert.False(before.GateMet);
        Assert.Equal(new DateOnly(2027, 1, 15), before.DlpEligibleOn);

        var onDate = RetentionCalculator.EvaluateGate(rule, facts, new DateOnly(2027, 1, 15));
        Assert.True(onDate.GateMet);
    }

    [Fact]
    public void RetentionLedger_HeldReleasedReversal_PreservesNetBalanceInvariant()
    {
        var contractId = Guid.NewGuid();
        var held = RetentionLedgerEntry.CreateHeld(
            TenantA, contractId, Guid.NewGuid(), 100_000m, 0m, new DateOnly(2026, 12, 1), ActorA, Now).Value;
        var released = RetentionLedgerEntry.CreateReleased(
            TenantA, contractId, Guid.NewGuid(), 40_000m, held.BalanceAfter, new DateOnly(2026, 12, 5), ActorA, Now).Value;
        var reversal = RetentionLedgerEntry.CreateReversal(
            TenantA, released, released.BalanceAfter, new DateOnly(2026, 12, 6), ActorA, Now).Value;

        Assert.Equal(100_000m, held.BalanceAfter);
        Assert.Equal(60_000m, released.BalanceAfter);
        Assert.Equal(100_000m, reversal.BalanceAfter);

        var totals = RetentionCalculator.ComputeLedgerTotals([held, released, reversal]);
        Assert.Equal(100_000m, totals.TotalHeld);
        Assert.Equal(0m, totals.TotalReleased);
        Assert.Equal(100_000m, totals.CurrentBalance);
    }

    [Fact]
    public void RetentionRelease_BlocksSelfApproval_AndAllowsDifferentApprover()
    {
        var release = RetentionRelease.CreateRequest(
            TenantA,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "RRL-0001",
            RetentionReleaseStage.PreliminaryHandover,
            50_000m,
            "{}",
            new DateOnly(2027, 1, 15),
            "Stage 1 release",
            ActorA,
            Now).Value;

        var selfApprove = release.Approve(null, "self", 50_000m, ActorA, Now);
        Assert.True(selfApprove.IsFailure);
        Assert.Equal(ContractsErrorCodes.SelfApprovalNotAllowed, selfApprove.Error.Code);

        var validApprove = release.Approve(45_000m, "approved partial", 50_000m, ActorB, Now);
        Assert.True(validApprove.IsSuccess);
        Assert.Equal(RetentionReleaseStatus.Approved, release.Status);
        Assert.Equal(45_000m, release.ApprovedAmount);
    }

    [Fact]
    public void ContractSign_RejectsRetentionRulesNotSummingTo100()
    {
        var terms = new CreateContractVersionTermsRequest(
            ContractValue: 1_000_000m,
            StartDate: new DateOnly(2026, 1, 1),
            CompletionDate: new DateOnly(2026, 12, 31),
            DefectsLiabilityMonths: 12,
            PaymentTermsDays: 30,
            ApplicationCycleDay: null,
            AdvancePct: 10m,
            AdvanceRecoveryPct: 10m,
            RetentionPct: 5m,
            RetentionCapPct: null,
            VatTaxCodeId: Guid.NewGuid(),
            VatRatePct: 14m,
            CertificateRoundingScale: 0,
            RetentionReleaseRules:
            [
                new RetentionReleaseRuleInput("preliminary_handover", 40m),
                new RetentionReleaseRuleInput("final_handover", 50m)
            ]);

        var contract = ClientContract.CreateDraft(
            TenantA,
            Guid.NewGuid(),
            "CT-0001",
            Guid.NewGuid(),
            "Test Contract",
            ContractType.Measure,
            "EGP",
            terms,
            externalRef: null,
            ActorA,
            Now).Value;

        var signResult = contract.Sign(
            new DateOnly(2026, 1, 1),
            boqTotal: 1_000_000m,
            hasActiveBoqLineItems: true,
            boqMismatchAcknowledged: false,
            boqMismatchReason: null,
            ActorA,
            Now);

        Assert.True(signResult.IsFailure);
        Assert.Equal(ContractsErrorCodes.RetentionRulesNot100, signResult.Error.Code);
    }

    [Fact]
    public void RetentionLedger_ReverseHeldAndSequentialReversals_EnforceInvariants()
    {
        var contractId = Guid.NewGuid();
        var held1 = RetentionLedgerEntry.CreateHeld(
            TenantA, contractId, Guid.NewGuid(), 60_000m, 0m, new DateOnly(2026, 12, 1), ActorA, Now).Value;
        var held2 = RetentionLedgerEntry.CreateHeld(
            TenantA, contractId, Guid.NewGuid(), 40_000m, held1.BalanceAfter, new DateOnly(2026, 12, 2), ActorA, Now).Value;
        var rev1 = RetentionLedgerEntry.CreateReversal(
            TenantA, held1, held2.BalanceAfter, new DateOnly(2026, 12, 3), ActorA, Now).Value;
        var rev2 = RetentionLedgerEntry.CreateReversal(
            TenantA, held2, rev1.BalanceAfter, new DateOnly(2026, 12, 4), ActorA, Now).Value;

        Assert.Equal(40_000m, rev1.BalanceAfter);
        Assert.Equal(0m, rev2.BalanceAfter);

        var totals = RetentionCalculator.ComputeLedgerTotals([held1, held2, rev1, rev2]);
        Assert.Equal(0m, totals.TotalHeld);
        Assert.Equal(0m, totals.TotalReleased);
        Assert.Equal(0m, totals.CurrentBalance);

        var revOfRev = RetentionLedgerEntry.CreateReversal(
            TenantA, rev1, rev2.BalanceAfter, new DateOnly(2026, 12, 5), ActorA, Now);
        Assert.True(revOfRev.IsFailure);
        Assert.Equal(ContractsErrorCodes.InvalidTransition, revOfRev.Error.Code);
    }

    [Fact]
    public void ContractAmendment_ClonesRulesAndEnforces100PercentOnSign()
    {
        var terms = new CreateContractVersionTermsRequest(
            ContractValue: 1_000_000m,
            StartDate: new DateOnly(2026, 1, 1),
            CompletionDate: new DateOnly(2026, 12, 31),
            DefectsLiabilityMonths: 12,
            PaymentTermsDays: 30,
            ApplicationCycleDay: null,
            AdvancePct: 10m,
            AdvanceRecoveryPct: 10m,
            RetentionPct: 5m,
            RetentionCapPct: null,
            VatTaxCodeId: Guid.NewGuid(),
            VatRatePct: 14m,
            CertificateRoundingScale: 0,
            RetentionReleaseRules:
            [
                new RetentionReleaseRuleInput("preliminary_handover", 50m),
                new RetentionReleaseRuleInput("after_dlp", 50m, true, 12)
            ]);

        var contract = ClientContract.CreateDraft(
            TenantA,
            Guid.NewGuid(),
            "CT-0002",
            Guid.NewGuid(),
            "Amendment Test Contract",
            ContractType.Measure,
            "EGP",
            terms,
            externalRef: null,
            ActorA,
            Now).Value;

        Assert.True(contract.Sign(new DateOnly(2026, 1, 1), 1_000_000m, true, false, null, ActorA, Now).IsSuccess);
        Assert.True(contract.Start(ActorA, Now).IsSuccess);

        var amendRes = contract.StartAmendment("Adjust retention split", null, ActorA, Now);
        Assert.True(amendRes.IsSuccess);
        var v2 = amendRes.Value;
        Assert.Equal(2, v2.RetentionReleaseRules.Count);

        var badUpdate = v2.UpdateDraft(new UpdateContractVersionRequest(
            1_000_000m, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), 12, 30, null,
            10m, 10m, 5m, null, terms.VatTaxCodeId, 14m, 0, null, null, 10m, null,
            [new RetentionReleaseRuleInput("preliminary_handover", 70m)]), ActorA, Now);
        Assert.True(badUpdate.IsSuccess);

        var badSign = contract.SignAmendment(v2.Id, new DateOnly(2026, 2, 1), ActorA, Now);
        Assert.True(badSign.IsFailure);
        Assert.Equal(ContractsErrorCodes.RetentionRulesNot100, badSign.Error.Code);

        var goodUpdate = v2.UpdateDraft(new UpdateContractVersionRequest(
            1_000_000m, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), 12, 30, null,
            10m, 10m, 5m, null, terms.VatTaxCodeId, 14m, 0, null, null, 10m, null,
            [
                new RetentionReleaseRuleInput("preliminary_handover", 60m),
                new RetentionReleaseRuleInput("final_handover", 40m)
            ]), ActorA, Now);
        Assert.True(goodUpdate.IsSuccess);

        var goodSign = contract.SignAmendment(v2.Id, new DateOnly(2026, 2, 1), ActorA, Now);
        Assert.True(goodSign.IsSuccess);
    }
}
