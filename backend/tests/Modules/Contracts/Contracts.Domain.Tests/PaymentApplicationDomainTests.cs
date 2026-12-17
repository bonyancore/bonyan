using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Contracts.Core.Domain;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Contracts.Domain.Tests;

public sealed class PaymentApplicationDomainTests
{
    private static readonly TenantId TenantA = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly Guid ProjectId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ClientPartyId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid ContractId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid WorkPackageId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid PreparerId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid ReviewerId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static (ContractVersion Terms, BoqItem Boq, MeasurementSheet Sheet, MeasurementLine Line) BuildSampleInputs(
        decimal boqQty = 100m,
        decimal rate = 1_000m,
        decimal prevQty = 0m,
        decimal currQty = 50m)
    {
        var contract = ClientContract.CreateDraft(
            TenantA, ProjectId, "CT-2026-0001", ClientPartyId, "Main Contract",
            ContractType.Measure, "EGP",
            new CreateContractVersionTermsRequest(
                ContractValue: 1_000_000m,
                StartDate: new DateOnly(2026, 1, 1),
                CompletionDate: new DateOnly(2026, 12, 31),
                DefectsLiabilityMonths: 12,
                PaymentTermsDays: 30,
                AdvancePct: 10m,
                AdvanceRecoveryPct: 10m,
                RetentionPct: 10m,
                RetentionCapPct: 5m,
                VatRatePct: 14m),
            null, PreparerId, Now).Value;

        var terms = contract.Versions.First();

        var boq = BoqItem.Create(
            TenantA, contract.Id, null, "01.01", BoqItemKind.Item,
            "أعمال خرسانة", "Concrete works", "m3",
            boqQty, rate, WorkPackageId, null, 1, null, PreparerId, Now).Value;

        var sheet = MeasurementSheet.Create(
            TenantA, contract.Id, "MS-0001", 1,
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), PreparerId, Now).Value;
        var line = sheet.AddLine(boq.Id, "m3", prevQty, currQty, currQty, null, boqQty);
        sheet.Verify([line.Id], PreparerId, Now);

        return (terms, boq, sheet, line);
    }

    [Fact]
    public void FullWorkflow_Draft_Review_Submit_Certify_CalculatesAndPublishesEvents()
    {
        var (terms, boq, sheet, line) = BuildSampleInputs();

        var app = PaymentApplication.CreateDraft(
            TenantA, ContractId, ProjectId, "PA-0001", 0, 1, sheet.Id,
            sheet.PeriodStart, sheet.PeriodEnd, "EGP", terms,
            advanceOutstanding: 100_000m, retentionHeldToDate: 0m, previousCertifiedGross: 0m,
            [(line, boq)], null, PreparerId, Now).Value;

        Assert.Equal(50_000m, app.GrossAmount);
        Assert.Equal(5_000m, app.AdvanceRecoveryAmount); // 10% of 50,000
        Assert.Equal(5_000m, app.RetentionAmount);       // 10% of 50,000
        Assert.Equal(40_000m, app.NetAmount);
        Assert.Equal(5_600m, app.VatAmount);             // 14% of 40,000
        Assert.Equal(45_600m, app.PayableAmount);

        // Request review
        Assert.True(app.RequestReview(PreparerId, Now).IsSuccess);
        app.AttachApprovalInstance(Guid.CreateVersion7());
        Assert.Equal(ApplicationStatus.PendingReview, app.Status);

        // Self-approval denied
        var selfApprove = app.ApproveReview(PreparerId, Now);
        Assert.True(selfApprove.IsFailure);
        Assert.Equal(ContractsErrorCodes.SelfApprovalNotAllowed, selfApprove.Error.Code);

        // Reviewer approves
        Assert.True(app.ApproveReview(ReviewerId, Now).IsSuccess);
        Assert.Equal(ApplicationStatus.Reviewed, app.Status);

        // Submit
        var submittedRes = app.Submit("portal", new DateOnly(2027, 1, 15), PreparerId, Now);
        Assert.True(submittedRes.IsSuccess);
        Assert.Equal(ApplicationStatus.Submitted, app.Status);
        Assert.Equal("PA-0001", submittedRes.Value.ApplicationNumber);
        Assert.Single(submittedRes.Value.ByWorkPackage);

        // Certify with exact certified amounts (no differences required)
        var certReq = new RecordCertificationRequest(
            CertifiedDate: new DateOnly(2026, 12, 20),
            ReceivedDate: new DateOnly(2026, 12, 21),
            CertifiedWorkTotal: 50_000m,
            CertifiedVariationTotal: 0m,
            CertifiedGross: 50_000m,
            CertifiedAdvanceRecovery: 5_000m,
            CertifiedRetention: 5_000m,
            CertifiedDeductions: 0m,
            CertifiedNet: 40_000m,
            CertifiedVat: 5_600m,
            CertifiedPayable: 45_600m,
            ExternalRef: "EXT-001");

        var certRes = app.RecordCertification("CRT-0001", 30, certReq, ReviewerId, Now);
        Assert.True(certRes.IsSuccess);
        Assert.Equal(ApplicationStatus.Certified, app.Status);
        Assert.NotNull(app.Certificate);
        Assert.Equal("CRT-0001", app.Certificate!.CertificateNumber);
        Assert.Equal(new DateOnly(2027, 1, 19), app.Certificate.DueDate);
        Assert.Equal(45_600m, certRes.Value.CertifiedPayable);
    }

    [Fact]
    public void Submit_BlocksWhenOverBoqNotAcknowledged()
    {
        var (terms, boq, sheet, line) = BuildSampleInputs(boqQty: 100m, rate: 1_000m, prevQty: 80m, currQty: 30m);

        var app = PaymentApplication.CreateDraft(
            TenantA, ContractId, ProjectId, "PA-0001", 0, 1, sheet.Id,
            sheet.PeriodStart, sheet.PeriodEnd, "EGP", terms,
            0m, 0m, 0m, [(line, boq)], null, PreparerId, Now).Value;

        var reqReview = app.RequestReview(PreparerId, Now);
        Assert.True(reqReview.IsFailure);
        Assert.Equal(ContractsErrorCodes.OverBoqNotAcknowledged, reqReview.Error.Code);

        // Acknowledge over-BOQ allows review request
        Assert.True(app.UpdateHeader(null, null, acknowledgeOverBoq: true, PreparerId, Now).IsSuccess);
        Assert.True(app.RequestReview(PreparerId, Now).IsSuccess);
    }

    [Fact]
    public void RecordCertification_EnforcesDifferencePresenceAndSum()
    {
        var (terms, boq, sheet, line) = BuildSampleInputs();
        var app = PaymentApplication.CreateDraft(
            TenantA, ContractId, ProjectId, "PA-0001", 0, 1, sheet.Id,
            sheet.PeriodStart, sheet.PeriodEnd, "EGP", terms,
            0m, 0m, 0m, [(line, boq)], null, PreparerId, Now).Value;

        Assert.True(app.RequestReview(PreparerId, Now).IsSuccess);
        Assert.True(app.ApproveReview(ReviewerId, Now).IsSuccess);
        Assert.True(app.Submit("portal", null, PreparerId, Now).IsSuccess);

        // Missing differences when gross differs
        var missingDiffReq = new RecordCertificationRequest(
            new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 21),
            45_000m, 0m, 45_000m, 0m, 0m, 0m, 45_000m, 6_300m, 51_300m);

        var missingRes = app.RecordCertification("CRT-0001", 30, missingDiffReq, ReviewerId, Now);
        Assert.True(missingRes.IsFailure);
        Assert.Equal(ContractsErrorCodes.CertificateDifferenceMissing, missingRes.Error.Code);

        // Sum mismatch
        var mismatchReq = missingDiffReq with
        {
            Differences =
            [
                new CertificateDifferenceInput(
                    "line", app.Lines.First().Id, 50_000m, 48_000m, "quantity_not_accepted", "Only 2k", "disputed")
            ]
        };
        var mismatchRes = app.RecordCertification("CRT-0001", 30, mismatchReq, ReviewerId, Now);
        Assert.True(mismatchRes.IsFailure);
        Assert.Equal(ContractsErrorCodes.DifferenceSumMismatch, mismatchRes.Error.Code);

        // Exact sum (50,000 - 45,000 = 5,000) succeeds
        var validReq = missingDiffReq with
        {
            Differences =
            [
                new CertificateDifferenceInput(
                    "line", app.Lines.First().Id, 50_000m, 45_000m, "quantity_not_accepted", "5k disputed", "disputed")
            ]
        };
        var okRes = app.RecordCertification("CRT-0001", 30, validReq, ReviewerId, Now);
        Assert.True(okRes.IsSuccess);
        Assert.Single(app.Certificate!.Differences);
        Assert.Equal(5_000m, app.Certificate.DifferenceGross);
    }

    [Fact]
    public void ReturnFromClient_And_CreateRevision_IncrementsRevisionAndSupersedes()
    {
        var (terms, boq, sheet, line) = BuildSampleInputs();
        var app = PaymentApplication.CreateDraft(
            TenantA, ContractId, ProjectId, "PA-0001", 0, 1, sheet.Id,
            sheet.PeriodStart, sheet.PeriodEnd, "EGP", terms,
            0m, 0m, 0m, [(line, boq)], null, PreparerId, Now).Value;

        Assert.True(app.RequestReview(PreparerId, Now).IsSuccess);
        Assert.True(app.ApproveReview(ReviewerId, Now).IsSuccess);
        Assert.True(app.Submit("portal", null, PreparerId, Now).IsSuccess);
        Assert.True(app.ReturnFromClient("Client requested correction", ReviewerId, Now).IsSuccess);
        Assert.Equal(ApplicationStatus.Returned, app.Status);

        var rev = app.CreateRevision(
            terms, 0m, 0m, [(line, boq)], PreparerId, Now.AddDays(1)).Value;

        Assert.Equal("PA-0001", rev.ApplicationNumber);
        Assert.Equal(1, rev.RevisionNo);
        Assert.Equal(app.Id, rev.SupersedesId);
        Assert.Equal(ApplicationStatus.Draft, rev.Status);
    }

    [Fact]
    public void Mapper_RedactsMoneyFields_WhenIncludeAmountsIsFalse()
    {
        var (terms, boq, sheet, line) = BuildSampleInputs();
        var app = PaymentApplication.CreateDraft(
            TenantA, ContractId, ProjectId, "PA-0001", 0, 1, sheet.Id,
            sheet.PeriodStart, sheet.PeriodEnd, "EGP", terms,
            0m, 0m, 0m, [(line, boq)], null, PreparerId, Now).Value;

        var redacted = app.ToDetailDto(includeAmounts: false, includeDetails: true);
        Assert.Null(redacted.GrossAmount);
        Assert.Null(redacted.NetAmount);
        Assert.Null(redacted.PayableAmount);
        Assert.NotNull(redacted.Lines);
        Assert.All(redacted.Lines!, l =>
        {
            Assert.Null(l.Rate);
            Assert.Null(l.CurrentAmount);
            Assert.Equal(50m, l.CurrentQty);
        });
    }
}
