using Construction.Contracts.Contracts.Events;
using Construction.Cost.Contracts;
using Construction.Cost.Core.Domain.Contracts;
using Construction.Cost.Infrastructure.Integration.Acl;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Cost.Domain.Tests.Contracts;

public sealed class ContractsEventMapperTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly Guid Project = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid Contract = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid WpA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid WpB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTimeOffset At = new(2026, 12, 27, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ContractSigned_MapAllFieldsAfterFourDecimalRounding()
    {
        var payload = new ContractSignedV1(
            ContractId: Contract,
            VersionId: Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"),
            ProjectId: Project,
            ClientPartyId: Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee"),
            ContractNumber: "CON-001",
            ContractType: "Lump_Sum",
            Currency: " sar ",
            Value: 1_000_000.00005m,
            StartDate: new DateOnly(2026, 1, 1),
            CompletionDate: new DateOnly(2026, 12, 31),
            RetentionPct: 5m,
            AdvancePct: 10m,
            AdvanceRecoveryPct: 20m,
            VatRatePct: 15m,
            PaymentTermsDays: 30,
            BoqTotal: 1_000_000m,
            SignedDate: new DateOnly(2025, 12, 20));
        var eventId = Guid.NewGuid();
        var entityId = Guid.NewGuid();

        var value = ContractsEventMapper.MapContractSigned(entityId, Tenant, payload, eventId, At);

        Assert.Equal(entityId, value.Id);
        Assert.Equal(Tenant, value.TenantId);
        Assert.Equal(Project, value.ProjectId);
        Assert.Equal(Contract, value.ContractId);
        Assert.Equal("SAR", value.Currency);
        Assert.Equal("lump_sum", value.ContractType);
        Assert.Equal(1_000_000.0001m, value.ContractValue);
        Assert.Equal(5m, value.RetentionPct);
        Assert.Equal(30, value.PaymentTermsDays);
        Assert.Equal(eventId, value.SourceEventId);
        Assert.Equal(At, value.CreatedAt);
    }

    [Fact]
    public void VariationApproved_MapsSignedAmountAndVariationType()
    {
        var payload = new VariationOrderApprovedV1(
            VariationOrderId: Guid.NewGuid(),
            VariationNumber: "VO-001",
            ContractId: Contract,
            ProjectId: Project,
            VariationType: " Omission ",
            ApprovedAmount: -1_234.56789m,
            Currency: "usd",
            TimeImpactDays: 7,
            BoqItemId: null,
            ApprovedBy: Guid.NewGuid(),
            ApprovedAt: At);
        var budgetId = Guid.NewGuid();

        var proposal = ContractsEventMapper.MapVariationApproved(
            Guid.NewGuid(), Tenant, budgetId, payload, Guid.NewGuid(), At.AddHours(1));

        Assert.Equal(budgetId, proposal.BudgetId);
        Assert.Equal("omission", proposal.VariationType);
        Assert.Equal(-1_234.5679m, proposal.ApprovedAmount);
        Assert.Equal("USD", proposal.Currency);
        Assert.Equal(7, proposal.TimeImpactDays);
        Assert.Equal(CostBudgetRevisionProposal.PendingStatus, proposal.Status);
        Assert.Equal(At, proposal.ApprovedAt);
        Assert.Equal(At.AddHours(1), proposal.CreatedAt);
    }

    [Fact]
    public void VariationApproved_AdditionWithNonPositiveAmountIsRejected()
    {
        var payload = new VariationOrderApprovedV1(
            Guid.NewGuid(), "VO-002", Contract, Project, "addition", -10m, "SAR",
            null, null, Guid.NewGuid(), At);

        var error = Assert.Throws<DomainRuleViolation>(() =>
            ContractsEventMapper.MapVariationApproved(Guid.NewGuid(), Tenant, Guid.NewGuid(), payload, Guid.NewGuid(), At));

        Assert.Equal(CostErrorCodes.LineInvalid, error.Code);
    }

    [Fact]
    public void VariationApproved_MissingProjectIsRejected()
    {
        var payload = new VariationOrderApprovedV1(
            Guid.NewGuid(), "VO-003", Contract, Guid.Empty, "addition", 10m, "SAR",
            null, null, Guid.NewGuid(), At);

        var error = Assert.Throws<DomainRuleViolation>(() =>
            ContractsEventMapper.MapVariationApproved(Guid.NewGuid(), Tenant, Guid.NewGuid(), payload, Guid.NewGuid(), At));

        Assert.Equal(CostErrorCodes.BudgetProjectRequired, error.Code);
    }

    [Fact]
    public void PaymentApplicationCertified_MergesDuplicateWorkPackagesAndAbsorbsResidual()
    {
        var applicationId = Guid.NewGuid();
        var certificateId = Guid.NewGuid();
        var payload = new PaymentApplicationCertifiedV1(
            ApplicationId: applicationId,
            CertificateId: certificateId,
            ContractId: Contract,
            ProjectId: Project,
            CertifiedGross: 100m,
            CertifiedRetention: 5m,
            CertifiedAdvanceRecovery: 10m,
            CertifiedNet: 75m,
            CertifiedVat: 11.25m,
            CertifiedPayable: 86.25m,
            CertifiedDate: new DateOnly(2026, 12, 20),
            DueDate: new DateOnly(2027, 1, 19),
            Currency: "sar",
            ByWorkPackage:
            [
                new WorkPackageAmountV1(WpA, 20.00001m),
                new WorkPackageAmountV1(WpB, 33.3333m),
                new WorkPackageAmountV1(WpB, 46.6666m)
            ]);

        var draft = ContractsEventMapper.MapCertifiedRevenue(payload);

        Assert.Equal(applicationId, draft.ApplicationId);
        Assert.Equal(certificateId, draft.CertificateId);
        Assert.Equal("SAR", draft.Currency);
        Assert.Equal(100m, draft.Amounts.Gross);
        Assert.Equal(86.25m, draft.Amounts.Payable);
        Assert.Equal(2, draft.Lines.Count);
        Assert.Equal(100m, draft.Lines.Sum(line => line.Amount));
        Assert.Equal(20.0000m, draft.Lines.Single(line => line.WorkPackageId == WpA).Amount);
        Assert.Equal(80m, draft.Lines.Single(line => line.WorkPackageId == WpB).Amount);
    }

    [Fact]
    public void PaymentApplicationCertified_NoWorkPackagesCreatesUnallocatedRevenue()
    {
        var payload = new PaymentApplicationCertifiedV1(
            Guid.NewGuid(), Guid.NewGuid(), Contract, Project,
            50m, 0m, 0m, 50m, 7.5m, 57.5m,
            new DateOnly(2026, 12, 20), new DateOnly(2027, 1, 19), "SAR",
            []);

        var draft = ContractsEventMapper.MapCertifiedRevenue(payload);

        var line = Assert.Single(draft.Lines);
        Assert.Null(line.WorkPackageId);
        Assert.Equal(50m, line.Amount);
    }

    [Fact]
    public void PaymentApplicationCertified_MissingProjectAndInvalidCurrencyUseExistingCodes()
    {
        var missingProject = new PaymentApplicationCertifiedV1(
            Guid.NewGuid(), Guid.NewGuid(), Contract, Guid.Empty,
            50m, 0m, 0m, 50m, 0m, 50m,
            new DateOnly(2026, 12, 20), new DateOnly(2027, 1, 19), "SAR", []);
        var projectError = Assert.Throws<DomainRuleViolation>(() =>
            ContractsEventMapper.MapCertifiedRevenue(missingProject));
        Assert.Equal(CostErrorCodes.LedgerProjectRequired, projectError.Code);

        var badCurrency = missingProject with { ProjectId = Project, Currency = "US" };
        var currencyError = Assert.Throws<DomainRuleViolation>(() =>
            ContractsEventMapper.MapCertifiedRevenue(badCurrency));
        Assert.Equal(CostErrorCodes.CurrencyNotSupported, currencyError.Code);
    }

    [Fact]
    public void ContractValue_RejectsDateOrderPctAndValueBounds()
    {
        var badDates = Assert.Throws<DomainRuleViolation>(() =>
            CostContractValue.Create(
                Guid.NewGuid(), Tenant, Project, Contract, Guid.NewGuid(), Guid.NewGuid(),
                "CON-001", "lump_sum", "SAR", 100m, 100m, 5m, 10m, 20m, 15m, 30,
                new DateOnly(2026, 12, 31), new DateOnly(2026, 1, 1), new DateOnly(2025, 12, 20),
                Guid.NewGuid(), At));
        Assert.Equal(CostErrorCodes.LineInvalid, badDates.Code);

        var badPercent = Assert.Throws<DomainRuleViolation>(() =>
            CostContractValue.Create(
                Guid.NewGuid(), Tenant, Project, Contract, Guid.NewGuid(), Guid.NewGuid(),
                "CON-001", "lump_sum", "SAR", 100m, 100m, 105m, 10m, 20m, 15m, 30,
                new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), new DateOnly(2025, 12, 20),
                Guid.NewGuid(), At));
        Assert.Equal(CostErrorCodes.LineInvalid, badPercent.Code);

        var negativeValue = Assert.Throws<DomainRuleViolation>(() =>
            CostContractValue.Create(
                Guid.NewGuid(), Tenant, Project, Contract, Guid.NewGuid(), Guid.NewGuid(),
                "CON-001", "lump_sum", "SAR", -1m, 100m, 5m, 10m, 20m, 15m, 30,
                new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), new DateOnly(2025, 12, 20),
                Guid.NewGuid(), At));
        Assert.Equal(CostErrorCodes.LineInvalid, negativeValue.Code);
    }

    [Fact]
    public void RevenueCertification_CreatesLinesAndKeepsPlacementFlags()
    {
        var draft = CertifiedRevenueDraft.Create(
            Project, Contract, Guid.NewGuid(), Guid.NewGuid(), "SAR",
            100m, 5m, 10m, 75m, 11.25m, 86.25m,
            new DateOnly(2026, 12, 20), new DateOnly(2027, 1, 19),
            [
                new RevenueLineAllocation(WpA, 40m),
                new RevenueLineAllocation(WpB, 60m)
            ]);
        var periodId = Guid.NewGuid();
        var placement = new RevenuePostingPlacement(periodId, null, IsLatePosting: false, IsSuspended: false);

        var certification = CostRevenueCertification.Create(
            Guid.NewGuid(), Tenant, draft, placement, Guid.NewGuid(), At);

        Assert.Equal(periodId, certification.PeriodId);
        Assert.False(certification.IsLatePosting);
        Assert.False(certification.IsSuspended);
        Assert.Equal(2, certification.Lines.Count);
        Assert.Equal(100m, certification.Lines.Sum(line => line.GrossAmount));
        Assert.Equal(86.25m, certification.CertifiedPayable);

        var late = CostRevenueCertification.Create(
            Guid.NewGuid(), Tenant, draft,
            new RevenuePostingPlacement(periodId, new DateOnly(2026, 12, 20), IsLatePosting: true, IsSuspended: false),
            Guid.NewGuid(), At);
        Assert.True(late.IsLatePosting);
        Assert.Equal(new DateOnly(2026, 12, 20), late.OriginalPostingDate);

        var suspended = CostRevenueCertification.Create(
            Guid.NewGuid(), Tenant, draft,
            new RevenuePostingPlacement(periodId, new DateOnly(2026, 12, 20), IsLatePosting: true, IsSuspended: true),
            Guid.NewGuid(), At);
        Assert.True(suspended.IsSuspended);
    }

    [Fact]
    public void RevenueCertification_NonSuspendedPostingNeedsAPeriod()
    {
        var draft = CertifiedRevenueDraft.Create(
            Project, Contract, Guid.NewGuid(), Guid.NewGuid(), "SAR",
            10m, 0m, 0m, 10m, 0m, 10m,
            new DateOnly(2026, 12, 20), new DateOnly(2027, 1, 19), []);

        var error = Assert.Throws<DomainRuleViolation>(() =>
            CostRevenueCertification.Create(
                Guid.NewGuid(), Tenant, draft,
                new RevenuePostingPlacement(null, null, IsLatePosting: false, IsSuspended: false),
                Guid.NewGuid(), At));

        Assert.Equal(CostErrorCodes.PeriodClosed, error.Code);
    }
}
