using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Contracts.Events;
using Xunit;

namespace Construction.Procurement.Domain.Tests;

public sealed class PurchaseOrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_CalculatesLineVatHeaderDiscountAndBaseTotal()
    {
        var order = CreateOrder(headerDiscount: 100m, transport: 50m, transportVat: 14m);

        Assert.Equal(1000m, order.CurrentVersion.SubtotalAmount);
        Assert.Equal(133m, order.CurrentVersion.VatAmount);
        Assert.Equal(1083m, order.CurrentVersion.TotalAmount);
        Assert.Equal(950m, order.CurrentVersion.BaseTotalAmount);
    }

    [Fact]
    public void Create_IncludesOtherChargesInTotalsAndLandedUnitPrice()
    {
        var order = CreateOrder(headerDiscount: 100m, transport: 50m, transportVat: 14m, otherCharges: 30m);

        Assert.Equal(1113m, order.CurrentVersion.TotalAmount);
        Assert.Equal(980m, order.CurrentVersion.BaseTotalAmount);
        var submitter = Guid.NewGuid();
        var approvalId = Guid.NewGuid();
        order.SubmitForApproval(approvalId, submitter, ProcurementBudgetDecision.WithinBudget, null, Now);
        order.ApplyApprovalOutcome(approvalId, true, Guid.NewGuid(), null, Now.AddMinutes(1));
        order.Issue(Guid.NewGuid(), supplierEligible: true, periodOpen: true, Now.AddMinutes(2));
        var issued = Assert.IsType<PurchaseOrderIssuedV1>(Assert.Single(order.PendingIntegrationEvents));
        Assert.Equal(98m, Assert.Single(issued.Lines).LandedUnitPrice);
    }

    [Fact]
    public void SubmitAndIssue_RequireAnApprovalOutcomeAndApprovedSupplier()
    {
        var order = CreateOrder();
        var approvalId = Guid.NewGuid();
        var submitter = Guid.NewGuid();
        order.SubmitForApproval(approvalId, submitter, ProcurementBudgetDecision.WithinBudget, null, Now);
        Assert.Equal(PurchaseOrderStatus.PendingApproval, order.Status);

        var separationError = Assert.Throws<DomainRuleViolation>(() =>
            order.ApplyApprovalOutcome(approvalId, true, submitter, null, Now.AddMinutes(1)));
        Assert.Equal("procurement.approver_separation_of_duties", separationError.Code);

        order.ApplyApprovalOutcome(approvalId, true, Guid.NewGuid(), null, Now.AddMinutes(2));
        var blockedError = Assert.Throws<DomainRuleViolation>(() => order.Issue(Guid.NewGuid(), false, true, Now.AddMinutes(3)));
        Assert.Equal("procurement.supplier_not_eligible", blockedError.Code);

        order.Issue(Guid.NewGuid(), true, true, Now.AddMinutes(4));
        Assert.Equal(PurchaseOrderStatus.Issued, order.Status);
        Assert.IsType<PurchaseOrderIssuedV1>(Assert.Single(order.PendingIntegrationEvents));
    }

    [Fact]
    public void HardBudgetBlock_RequiresOverrideReasonBeforeApprovalSubmission()
    {
        var order = CreateOrder();

        var error = Assert.Throws<DomainRuleViolation>(() => order.SubmitForApproval(
            Guid.NewGuid(), Guid.NewGuid(), ProcurementBudgetDecision.HardBlock, null, Now));

        Assert.Equal("procurement.po_over_budget", error.Code);
        Assert.Equal(PurchaseOrderStatus.Draft, order.Status);
    }

    [Fact]
    public void BudgetSnapshot_UsesExistingExposureAndProposedOrderAmount()
    {
        var within = ProcurementBudgetSnapshot.Evaluate(ProcurementBudgetMode.Warn, 1000m, 600m, 300m, "egp");
        var over = ProcurementBudgetSnapshot.Evaluate(ProcurementBudgetMode.Block, 1000m, 600m, 500m, "EGP");
        var off = ProcurementBudgetSnapshot.Evaluate(ProcurementBudgetMode.Off, null, null, 500m, "EGP");

        Assert.Equal(100m, within.RemainingAmount);
        Assert.Equal(ProcurementBudgetDecision.WithinBudget, within.Decision);
        Assert.Equal(-100m, over.RemainingAmount);
        Assert.Equal(100m, over.OverrunAmount);
        Assert.Equal(ProcurementBudgetDecision.HardBlock, over.Decision);
        Assert.Equal(ProcurementBudgetDecision.NotChecked, off.Decision);
    }

    [Fact]
    public void Amendment_UsesNextVersionAndKeepsCurrentVersionUntilApproved()
    {
        var order = CreateOrder();
        ApproveAndIssue(order);
        order.CreateAmendment("price change", Guid.NewGuid(), Now.AddDays(1));
        order.ReplaceAmendment(VersionInput(unitPrice: 120m), Guid.NewGuid(), Now.AddDays(1));

        Assert.Equal(1, order.CurrentVersionNo);
        Assert.Equal(2, order.PendingVersionNo);
        Assert.Equal(1200m, order.PendingVersion!.SubtotalAmount);

        order.SubmitForApproval(Guid.NewGuid(), Guid.NewGuid(), ProcurementBudgetDecision.WithinBudget, null, Now.AddDays(1));
        order.ApplyApprovalOutcome(order.ApprovalInstanceId!.Value, true, Guid.NewGuid(), null, Now.AddDays(2));

        Assert.Equal(2, order.CurrentVersionNo);
        Assert.Null(order.PendingVersionNo);
        Assert.Equal(PurchaseOrderStatus.Issued, order.Status);
        Assert.Equal(1200m, order.CurrentVersion.SubtotalAmount);
        Assert.IsType<PurchaseOrderChangedV1>(Assert.Single(order.PendingIntegrationEvents));
    }

    [Fact]
    public void Cancel_RejectsOrderWithReceiptOrInvoiceHistory()
    {
        var order = CreateOrder();
        ApproveAndIssue(order);

        var error = Assert.Throws<DomainRuleViolation>(() => order.Cancel("cancel", true, false, Guid.NewGuid(), Now.AddDays(1)));

        Assert.Equal("procurement.po_has_receipts", error.Code);
        Assert.Equal(PurchaseOrderStatus.Issued, order.Status);

        order.Cancel("cancelled by project", false, false, Guid.NewGuid(), Now.AddDays(1));
        Assert.IsType<PurchaseOrderCancelledV1>(Assert.Single(order.PendingIntegrationEvents));
    }

    private static void ApproveAndIssue(PurchaseOrder order)
    {
        var approvalId = Guid.NewGuid();
        order.SubmitForApproval(approvalId, Guid.NewGuid(), ProcurementBudgetDecision.WithinBudget, null, Now);
        order.ApplyApprovalOutcome(approvalId, true, Guid.NewGuid(), null, Now.AddMinutes(1));
        order.Issue(Guid.NewGuid(), true, true, Now.AddMinutes(2));
        order.DrainIntegrationEvents();
    }

    private static PurchaseOrder CreateOrder(decimal headerDiscount = 0m, decimal transport = 0m,
        decimal transportVat = 0m, decimal otherCharges = 0m) =>
        PurchaseOrder.Create(Guid.NewGuid(), TenantId.New(), "PO-0001", Guid.NewGuid(), Guid.NewGuid(),
            PurchaseOrderOrigin.Manual, null, null, null,
            VersionInput(headerDiscount, transport, transportVat, otherCharges: otherCharges), Guid.NewGuid(), Now);

    private static PurchaseOrderVersionInput VersionInput(
        decimal headerDiscount = 0m,
        decimal transport = 0m,
        decimal transportVat = 0m,
        decimal unitPrice = 100m,
        decimal otherCharges = 0m) => new(
        DateOnly.FromDateTime(Now.UtcDateTime), "EGP", 1m, headerDiscount, transport, transportVat,
        [new PurchaseOrderLineInput(null, null, null, "Cement", 10m, "BAG", unitPrice, 0m, 14m,
            Guid.NewGuid(), Guid.NewGuid(), DateOnly.FromDateTime(Now.UtcDateTime.AddDays(3)),
            [new PurchaseOrderDeliverySlotInput(DateOnly.FromDateTime(Now.UtcDateTime), 10m)])],
        OtherChargesAmount: otherCharges);
}
