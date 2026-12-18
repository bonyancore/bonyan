using Construction.Core.Contracts.Events;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Infrastructure.ReadModels;
using Xunit;

namespace Construction.Procurement.Domain.Tests;

public sealed class ProcurementPlanGapTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private static PurchaseOrder CreateIssuedOrder()
    {
        var order = PurchaseOrder.Create(Guid.NewGuid(), TenantId.New(), "PO-0001", Guid.NewGuid(), Guid.NewGuid(),
            PurchaseOrderOrigin.Manual, null, null, null,
            new PurchaseOrderVersionInput(
                DateOnly.FromDateTime(Now.UtcDateTime), "EGP", 1m, 0m, 0m, 0m,
                [new PurchaseOrderLineInput(null, null, null, "Cement", 10m, "BAG", 100m, 0m, 14m,
                    Guid.NewGuid(), Guid.NewGuid(), DateOnly.FromDateTime(Now.UtcDateTime.AddDays(3)),
                    [new PurchaseOrderDeliverySlotInput(DateOnly.FromDateTime(Now.UtcDateTime), 10m)])]),
            Guid.NewGuid(), Now);
        var approvalId = Guid.NewGuid();
        order.SubmitForApproval(approvalId, Guid.NewGuid(), ProcurementBudgetDecision.WithinBudget, null, Now);
        order.ApplyApprovalOutcome(approvalId, true, Guid.NewGuid(), null, Now.AddMinutes(1));
        order.Issue(Guid.NewGuid(), true, true, Now.AddMinutes(2));
        order.DrainIntegrationEvents();
        return order;
    }

    [Fact]
    public void Acknowledge_MovesIssuedOrderToAcknowledged()
    {
        var order = CreateIssuedOrder();

        order.Acknowledge(Guid.NewGuid(), Now.AddHours(1));

        Assert.Equal(PurchaseOrderStatus.Acknowledged, order.Status);
        Assert.Equal(Now.AddHours(1), order.AcknowledgedAt);
        var error = Assert.Throws<DomainRuleViolation>(() => order.Acknowledge(Guid.NewGuid(), Now.AddHours(2)));
        Assert.Equal("procurement.po_not_acknowledgeable", error.Code);
    }

    [Fact]
    public void ShortClose_RequiresReasonAndClosesOrder()
    {
        var order = CreateIssuedOrder();
        order.Acknowledge(Guid.NewGuid(), Now.AddHours(1));

        var error = Assert.Throws<DomainRuleViolation>(() => order.ShortClose("  ", Guid.NewGuid(), Now.AddHours(2)));
        Assert.Equal("procurement.po_short_close_reason_required", error.Code);

        order.ShortClose("remaining quantity no longer needed", Guid.NewGuid(), Now.AddHours(2));
        Assert.Equal(PurchaseOrderStatus.Closed, order.Status);
        Assert.Equal("remaining quantity no longer needed", order.ShortCloseReason);
    }

    [Fact]
    public void ShortClose_DraftOrder_IsRejected()
    {
        var order = PurchaseOrder.Create(Guid.NewGuid(), TenantId.New(), "PO-0002", Guid.NewGuid(), Guid.NewGuid(),
            PurchaseOrderOrigin.Manual, null, null, null,
            new PurchaseOrderVersionInput(
                DateOnly.FromDateTime(Now.UtcDateTime), "EGP", 1m, 0m, 0m, 0m,
                [new PurchaseOrderLineInput(null, null, null, "Cement", 10m, "BAG", 100m, 0m, 14m,
                    Guid.NewGuid(), Guid.NewGuid(), DateOnly.FromDateTime(Now.UtcDateTime.AddDays(3)),
                    [new PurchaseOrderDeliverySlotInput(DateOnly.FromDateTime(Now.UtcDateTime), 10m)])]),
            Guid.NewGuid(), Now);

        var error = Assert.Throws<DomainRuleViolation>(() =>
            order.ShortClose("reason", Guid.NewGuid(), Now.AddHours(1)));
        Assert.Equal("procurement.po_not_closable", error.Code);
    }

    [Fact]
    public void WorkPackageReadModel_AppliesUpdatedAndArchivedEvents()
    {
        var workPackageId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var model = WorkPackageReadModel.FromCreatedEvent(TenantId.New(), new WorkPackageCreatedV1(
            workPackageId, projectId, Guid.NewGuid(), null, "WP-01", "Structure", "active", "quantity", false));

        model.Apply(new WorkPackageUpdatedV1(workPackageId, projectId, ["status", "nameAr"], "on_hold", "active", NameAr: "Structure updated"));
        Assert.Equal("on_hold", model.Status);
        Assert.Equal("Structure updated", model.NameAr);

        model.Apply(new WorkPackageArchivedV1(workPackageId, projectId, "WP-01-ARCH"));
        Assert.Equal("archived", model.Status);
        Assert.Equal("WP-01-ARCH", model.Code);
    }
}
