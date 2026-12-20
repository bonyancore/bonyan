using System.Globalization;
using Construction.Contracts.Contracts;
using Construction.Contracts.Core.Domain;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Contracts.Domain.Tests;

public sealed class GuaranteeDomainTests
{
    private static readonly TenantId TenantA = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly Guid ContractId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ProjectId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid BankPartyId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid CreatorId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid OtherActorId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private static Guarantee CreateValid(
        GuaranteeType type = GuaranteeType.Performance,
        decimal amount = 100_000m,
        DateOnly? issueDate = null,
        DateOnly? expiryDate = null,
        bool reducesWithAdvance = false)
    {
        var issue = issueDate ?? new DateOnly(2026, 12, 1);
        var expiry = expiryDate ?? new DateOnly(2027, 6, 1);
        var result = Guarantee.Create(
            TenantA,
            ContractId,
            ProjectId,
            "GL-2026-0001",
            type,
            BankPartyId,
            "BANK-REF-001",
            amount,
            "sar",
            issue,
            expiry,
            reducesWithAdvance,
            Guid.NewGuid(),
            CreatorId,
            Now);

        Assert.True(result.IsSuccess);
        return result.Value;
    }

    [Fact]
    public void Create_ValidInputs_SetsActiveStatusCurrentAmountAndUppercaseCurrency()
    {
        var guarantee = CreateValid(amount: 250_000.12345m);

        Assert.Equal(GuaranteeStatus.Active, guarantee.Status);
        Assert.Equal(250_000.1235m, guarantee.Amount);
        Assert.Equal(250_000.1235m, guarantee.CurrentAmount);
        Assert.Equal("SAR", guarantee.Currency);
        Assert.Equal(CreatorId, guarantee.CreatedBy);
        Assert.False(guarantee.AlertSent30);
        Assert.False(guarantee.AlertSent7);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50)]
    public void Create_NonPositiveAmount_ReturnsValidationFailure(decimal amount)
    {
        var result = Guarantee.Create(
            TenantA,
            ContractId,
            ProjectId,
            "GL-2026-0001",
            GuaranteeType.Performance,
            BankPartyId,
            "BANK-REF-001",
            amount,
            "SAR",
            new DateOnly(2026, 12, 1),
            new DateOnly(2027, 6, 1),
            false,
            null,
            CreatorId,
            Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ContractsErrorCodes.CalcInvalidInput, result.Error.Code);
    }

    [Theory]
    [InlineData("2026-12-01", "2026-12-01")]
    [InlineData("2026-12-02", "2026-12-01")]
    public void Create_ExpiryNotAfterIssue_ReturnsGuaranteeDatesInvalid(string issueStr, string expiryStr)
    {
        var result = Guarantee.Create(
            TenantA,
            ContractId,
            ProjectId,
            "GL-2026-0001",
            GuaranteeType.Performance,
            BankPartyId,
            "BANK-REF-001",
            10_000m,
            "SAR",
            DateOnly.Parse(issueStr, CultureInfo.InvariantCulture),
            DateOnly.Parse(expiryStr, CultureInfo.InvariantCulture),
            false,
            null,
            CreatorId,
            Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ContractsErrorCodes.GuaranteeDatesInvalid, result.Error.Code);
    }

    [Fact]
    public void Renew_WithExtendedExpiry_MarksOldRenewedAndCreatesLinkedActiveGuarantee()
    {
        var original = CreateValid(expiryDate: new DateOnly(2027, 6, 1));
        var newFileId = Guid.NewGuid();

        var renewResult = original.Renew(
            "GL-2026-0002",
            new DateOnly(2027, 12, 1),
            120_000m,
            "BANK-REF-002",
            newFileId,
            "Extended for variation",
            OtherActorId,
            Now.AddDays(1));

        Assert.True(renewResult.IsSuccess);
        Assert.Equal(GuaranteeStatus.Renewed, original.Status);
        Assert.Equal("Extended for variation", original.ActionReason);

        var renewed = renewResult.Value;
        Assert.Equal(GuaranteeStatus.Active, renewed.Status);
        Assert.Equal(original.Id, renewed.RenewedFromId);
        Assert.Equal("GL-2026-0002", renewed.GuaranteeNumber);
        Assert.Equal(120_000m, renewed.Amount);
        Assert.Equal("BANK-REF-002", renewed.BankRef);
        Assert.Equal(new DateOnly(2027, 6, 1), renewed.IssueDate);
        Assert.Equal(new DateOnly(2027, 12, 1), renewed.ExpiryDate);
    }

    [Fact]
    public void Renew_NonExtendingExpiry_ReturnsRenewalMustExtend()
    {
        var original = CreateValid(expiryDate: new DateOnly(2027, 6, 1));

        var sameDate = original.Renew(
            "GL-2026-0002",
            new DateOnly(2027, 6, 1),
            null,
            null,
            null,
            null,
            OtherActorId,
            Now.AddDays(1));

        Assert.True(sameDate.IsFailure);
        Assert.Equal(ContractsErrorCodes.RenewalMustExtend, sameDate.Error.Code);
        Assert.Equal(GuaranteeStatus.Active, original.Status);
    }

    [Fact]
    public void Release_SameUserAsCreator_ReturnsSelfApprovalNotAllowed()
    {
        var guarantee = CreateValid();

        var result = guarantee.Release(
            new DateOnly(2027, 1, 15),
            Guid.NewGuid(),
            "Project complete",
            CreatorId,
            Now.AddDays(5));

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.Equal(ContractsErrorCodes.SelfApprovalNotAllowed, result.Error.Code);
        Assert.Equal(GuaranteeStatus.Active, guarantee.Status);
    }

    [Fact]
    public void Release_EmptyFileId_ReturnsGuaranteeReleaseFileRequired()
    {
        var guarantee = CreateValid();

        var result = guarantee.Release(
            new DateOnly(2027, 1, 15),
            Guid.Empty,
            "Release without file",
            OtherActorId,
            Now.AddDays(5));

        Assert.True(result.IsFailure);
        Assert.Equal(ContractsErrorCodes.GuaranteeReleaseFileRequired, result.Error.Code);
    }

    [Fact]
    public void Release_DifferentActorWithFile_TransitionsToReleased()
    {
        var guarantee = CreateValid();
        var releaseFileId = Guid.NewGuid();
        var releaseDate = new DateOnly(2027, 1, 15);

        var result = guarantee.Release(
            releaseDate,
            releaseFileId,
            "Final acceptance signed",
            OtherActorId,
            Now.AddDays(5));

        Assert.True(result.IsSuccess);
        Assert.Equal(GuaranteeStatus.Released, guarantee.Status);
        Assert.Equal(releaseDate, guarantee.ReleaseDate);
        Assert.Equal(releaseFileId, guarantee.FileId);
        Assert.Equal("Final acceptance signed", guarantee.ActionReason);
    }

    [Fact]
    public void Call_ActiveGuarantee_AllowedEvenByCreatorWithReason()
    {
        var guarantee = CreateValid();

        var result = guarantee.Call("Contractor default notice", null, CreatorId, Now.AddDays(2));

        Assert.True(result.IsSuccess);
        Assert.Equal(GuaranteeStatus.Called, guarantee.Status);
        Assert.Equal("Contractor default notice", guarantee.ActionReason);
    }

    [Fact]
    public void Call_ExpiringOrTerminalGuarantee_ReturnsInvalidTransition()
    {
        var guarantee = CreateValid(expiryDate: new DateOnly(2026, 12, 20));
        guarantee.EvaluateExpiryScan(new DateOnly(2026, 12, 1), Now);
        Assert.Equal(GuaranteeStatus.Expiring, guarantee.Status);

        var callExpiring = guarantee.Call("Too late", null, OtherActorId, Now);
        Assert.True(callExpiring.IsFailure);
        Assert.Equal(ContractsErrorCodes.InvalidTransition, callExpiring.Error.Code);
    }

    [Fact]
    public void ApplyAdvanceReduction_ProportionalWithAwayFromZeroAndClamp()
    {
        var guarantee = CreateValid(
            type: GuaranteeType.AdvancePayment,
            amount: 100_000m,
            reducesWithAdvance: true);

        var changed = guarantee.ApplyAdvanceReduction(
            advanceOutstanding: 60_000m,
            advanceReceived: 100_000m,
            OtherActorId,
            Now.AddDays(10));

        Assert.True(changed);
        Assert.Equal(60_000m, guarantee.CurrentAmount);

        var clamped = guarantee.ApplyAdvanceReduction(
            advanceOutstanding: -5_000m,
            advanceReceived: 100_000m,
            OtherActorId,
            Now.AddDays(11));

        Assert.True(clamped);
        Assert.Equal(0m, guarantee.CurrentAmount);
    }

    [Fact]
    public void EvaluateExpiryScan_Triggers30Day7DayOnceAndMarksExpiredAfterExpiry()
    {
        var guarantee = CreateValid(
            issueDate: new DateOnly(2026, 1, 1),
            expiryDate: new DateOnly(2026, 12, 31));

        var day35 = guarantee.EvaluateExpiryScan(new DateOnly(2026, 11, 26), Now);
        Assert.False(day35.EmitExpiringAlert);
        Assert.False(day35.IsExpired);
        Assert.Equal(GuaranteeStatus.Active, guarantee.Status);

        var day30 = guarantee.EvaluateExpiryScan(new DateOnly(2026, 12, 1), Now);
        Assert.True(day30.EmitExpiringAlert);
        Assert.Equal(30, day30.DaysLeft);
        Assert.Equal(GuaranteeStatus.Expiring, guarantee.Status);
        Assert.True(guarantee.AlertSent30);
        Assert.False(guarantee.AlertSent7);

        var day20 = guarantee.EvaluateExpiryScan(new DateOnly(2026, 12, 11), Now);
        Assert.False(day20.EmitExpiringAlert);

        var day7 = guarantee.EvaluateExpiryScan(new DateOnly(2026, 12, 24), Now);
        Assert.True(day7.EmitExpiringAlert);
        Assert.Equal(7, day7.DaysLeft);
        Assert.True(guarantee.AlertSent7);

        var day5 = guarantee.EvaluateExpiryScan(new DateOnly(2026, 12, 26), Now);
        Assert.False(day5.EmitExpiringAlert);

        var expired = guarantee.EvaluateExpiryScan(new DateOnly(2027, 1, 1), Now);
        Assert.True(expired.IsExpired);
        Assert.False(expired.EmitExpiringAlert);
        Assert.Equal(GuaranteeStatus.Expired, guarantee.Status);
    }
}
