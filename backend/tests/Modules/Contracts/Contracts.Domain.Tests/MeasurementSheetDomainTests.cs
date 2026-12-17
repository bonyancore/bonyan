using Construction.Contracts.Contracts;
using Construction.Contracts.Core.Domain;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Contracts.Domain.Tests;

public sealed class MeasurementSheetDomainTests
{
    private static readonly TenantId TenantA = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly Guid ContractId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid BoqItemId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ActorId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_And_Verify_TransitionsDraftToVerified_WhenPositiveLinesVerified()
    {
        var sheet = MeasurementSheet.Create(
            TenantA, ContractId, "MS-0001", 1,
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), ActorId, Now).Value;

        var line = sheet.AddLine(BoqItemId, "m3", 10m, 25m, 25m, [Guid.CreateVersion7()], 100m);
        Assert.False(line.OverBoq);
        Assert.Equal(35m, line.CumulativeQty);

        // Cannot verify while positive line is unverified
        var failVerify = sheet.Verify(null, ActorId, Now.AddMinutes(5));
        Assert.True(failVerify.IsFailure);
        Assert.Equal(ContractsErrorCodes.MeasurementNotVerified, failVerify.Error.Code);

        // Verify with line id succeeds
        var okVerify = sheet.Verify([line.Id], ActorId, Now.AddMinutes(10));
        Assert.True(okVerify.IsSuccess);
        Assert.Equal(MeasurementStatus.Verified, sheet.Status);
        Assert.Equal(ActorId, sheet.VerifiedBy);
    }

    [Fact]
    public void UpdateLineQuantity_EnforcesNegativeCorrectionRules_AndFlagsOverBoq()
    {
        var sheet = MeasurementSheet.Create(
            TenantA, ContractId, "MS-0001", 1,
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), ActorId, Now).Value;

        var line = sheet.AddLine(BoqItemId, "m3", 80m, 10m, 10m, null, 100m);

        // Negative without correction flag fails
        var negNoFlag = sheet.UpdateLineQuantity(
            line.Id, -5m, isCorrection: false, correctionReason: null, canCorrectNegative: true,
            notes: null, boqCurrentQty: 100m, ActorId, Now);
        Assert.True(negNoFlag.IsFailure);
        Assert.Equal(ContractsErrorCodes.NegativeQuantity, negNoFlag.Error.Code);

        // Negative with correction flag but no permission fails
        var negNoPerm = sheet.UpdateLineQuantity(
            line.Id, -5m, isCorrection: true, correctionReason: "Overstated earlier", canCorrectNegative: false,
            notes: null, boqCurrentQty: 100m, ActorId, Now);
        Assert.True(negNoPerm.IsFailure);
        Assert.Equal(ContractsErrorCodes.NegativeQuantity, negNoPerm.Error.Code);

        // Negative with correction flag & permission but blank reason fails
        var negNoReason = sheet.UpdateLineQuantity(
            line.Id, -5m, isCorrection: true, correctionReason: "   ", canCorrectNegative: true,
            notes: null, boqCurrentQty: 100m, ActorId, Now);
        Assert.True(negNoReason.IsFailure);
        Assert.Equal(ContractsErrorCodes.CorrectionReasonRequired, negNoReason.Error.Code);

        // Valid negative correction succeeds
        var negOk = sheet.UpdateLineQuantity(
            line.Id, -5m, isCorrection: true, correctionReason: "Survey adjustment", canCorrectNegative: true,
            notes: "Adjusted", boqCurrentQty: 100m, ActorId, Now);
        Assert.True(negOk.IsSuccess);
        Assert.True(line.IsCorrection);
        Assert.Equal(75m, line.CumulativeQty);

        // Over-BOQ detection: previous 80 + current 30 = 110 > 100
        var overOk = sheet.UpdateLineQuantity(
            line.Id, 30m, isCorrection: false, correctionReason: null, canCorrectNegative: false,
            notes: null, boqCurrentQty: 100m, ActorId, Now);
        Assert.True(overOk.IsSuccess);
        Assert.True(line.OverBoq);
    }

    [Fact]
    public void Reopen_And_LockUnlock_RespectLifecycleInvariants()
    {
        var sheet = MeasurementSheet.Create(
            TenantA, ContractId, "MS-0001", 1,
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), ActorId, Now).Value;
        var line = sheet.AddLine(BoqItemId, "m3", 0m, 10m, 10m, null, 100m);

        Assert.True(sheet.Verify([line.Id], ActorId, Now).IsSuccess);

        // Cannot reopen if referenced by an application
        var reopenBlocked = sheet.Reopen(isReferencedByApplication: true, ActorId, Now);
        Assert.True(reopenBlocked.IsFailure);
        Assert.Equal(ContractsErrorCodes.InvalidTransition, reopenBlocked.Error.Code);

        // Reopen succeeds when unreferenced
        Assert.True(sheet.Reopen(isReferencedByApplication: false, ActorId, Now).IsSuccess);
        Assert.Equal(MeasurementStatus.Draft, sheet.Status);

        // Re-verify, lock, and unlock
        Assert.True(sheet.Verify([line.Id], ActorId, Now).IsSuccess);
        var appId = Guid.CreateVersion7();
        Assert.True(sheet.LockForApplication(appId, ActorId, Now).IsSuccess);
        Assert.Equal(MeasurementStatus.Locked, sheet.Status);
        Assert.Equal(appId, sheet.LockedByApplicationId);

        // Cannot edit locked sheet
        var editLocked = sheet.UpdateLineQuantity(line.Id, 15m, false, null, false, null, 100m, ActorId, Now);
        Assert.True(editLocked.IsFailure);
        Assert.Equal(ContractsErrorCodes.SheetNotEditable, editLocked.Error.Code);

        // Unlock from returned application returns to Verified
        Assert.True(sheet.UnlockFromReturnedApplication(appId, ActorId, Now).IsSuccess);
        Assert.Equal(MeasurementStatus.Verified, sheet.Status);
        Assert.Null(sheet.LockedByApplicationId);
    }

    [Fact]
    public void ApplySuggestions_CopiesUneditedLinesOnly_AndRejectsNonDraft()
    {
        var sheet = MeasurementSheet.Create(
            TenantA, ContractId, "MS-0001", 1,
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), ActorId, Now).Value;

        var boq2 = Guid.CreateVersion7();
        var line1 = sheet.AddLine(BoqItemId, "m3", 0m, 0m, 25m, [Guid.CreateVersion7()], 100m);
        var line2 = sheet.AddLine(boq2, "m3", 0m, 0m, 40m, [Guid.CreateVersion7()], 100m);

        // Manually edit line2 first (bumps RowVersion > 1)
        Assert.True(sheet.UpdateLineQuantity(line2.Id, 15m, false, null, false, null, 100m, ActorId, Now).IsSuccess);

        var boqQty = new Dictionary<Guid, decimal> { [BoqItemId] = 100m, [boq2] = 100m };
        var res = sheet.ApplySuggestions(null, boqQty, ActorId, Now);
        Assert.True(res.IsSuccess);
        Assert.Single(res.Value);
        Assert.Equal(line1.Id, res.Value[0].Id);
        Assert.Equal(25m, line1.CurrentQty);
        Assert.Equal(15m, line2.CurrentQty); // untouched because already edited

        // Verify sheet -> ApplySuggestions must fail with SheetNotEditable
        Assert.True(sheet.Verify([line1.Id, line2.Id], ActorId, Now).IsSuccess);
        var afterVerify = sheet.ApplySuggestions(null, boqQty, ActorId, Now);
        Assert.True(afterVerify.IsFailure);
        Assert.Equal(ContractsErrorCodes.SheetNotEditable, afterVerify.Error.Code);
    }

    [Fact]
    public void VerifyLine_RequiresExecutedFact_AndMarksSingleLineVerified()
    {
        var sheet = MeasurementSheet.Create(
            TenantA, ContractId, "MS-0001", 1,
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), ActorId, Now).Value;

        var boq2 = Guid.CreateVersion7();
        var lineWithFact = sheet.AddLine(BoqItemId, "m3", 0m, 10m, 10m, [Guid.CreateVersion7()], 100m);
        var lineWithoutFact = sheet.AddLine(boq2, "m3", 0m, 10m, null, null, 100m);

        var noFactRes = sheet.VerifyLine(lineWithoutFact.Id, ActorId, Now);
        Assert.True(noFactRes.IsFailure);
        Assert.Equal(ContractsErrorCodes.NoExecutedFact, noFactRes.Error.Code);
        Assert.False(lineWithoutFact.IsVerified);

        var okRes = sheet.VerifyLine(lineWithFact.Id, ActorId, Now);
        Assert.True(okRes.IsSuccess);
        Assert.True(lineWithFact.IsVerified);
    }
}
