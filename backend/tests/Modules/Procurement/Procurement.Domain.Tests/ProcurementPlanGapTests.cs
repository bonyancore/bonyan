using Construction.Core.Contracts.Events;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Contracts;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Infrastructure.Application;
using Construction.Procurement.Infrastructure.Documents;
using Construction.Procurement.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.ReadModels;
using Microsoft.EntityFrameworkCore;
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

    [Fact]
    public void StatusProgress_FollowsReceiptsInvoicePaymentAndReversal()
    {
        var order = CreateIssuedOrder();
        var actor = Guid.NewGuid();

        order.RecordReceiptProgress(allLinesFullyReceived: false, anyAccepted: true, actor, Now.AddHours(1));
        Assert.Equal(PurchaseOrderStatus.PartlyReceived, order.Status);

        order.RecordReceiptProgress(allLinesFullyReceived: true, anyAccepted: true, actor, Now.AddHours(2));
        Assert.Equal(PurchaseOrderStatus.Received, order.Status);

        order.MarkInvoiced(actor, Now.AddHours(3));
        Assert.Equal(PurchaseOrderStatus.Invoiced, order.Status);

        order.MarkPaid(actor, Now.AddHours(4));
        Assert.Equal(PurchaseOrderStatus.Paid, order.Status);

        order.RecordReceiptProgress(allLinesFullyReceived: false, anyAccepted: true, actor, Now.AddHours(5));
        Assert.Equal(PurchaseOrderStatus.Paid, order.Status);

        order.RevokePayment(actor, Now.AddHours(6));
        Assert.Equal(PurchaseOrderStatus.Invoiced, order.Status);
    }

    [Fact]
    public void ClosedOrder_IgnoresReceiptProgressAndInvoice()
    {
        var order = CreateIssuedOrder();
        var actor = Guid.NewGuid();
        order.ShortClose("balance no longer needed", actor, Now.AddHours(1));

        order.RecordReceiptProgress(allLinesFullyReceived: true, anyAccepted: true, actor, Now.AddHours(2));
        order.MarkInvoiced(actor, Now.AddHours(3));
        order.MarkPaid(actor, Now.AddHours(4));

        Assert.Equal(PurchaseOrderStatus.Closed, order.Status);
    }

    [Fact]
    public void ReceiptProgress_WithNoAcceptedQuantity_RestoresIssuedOrAcknowledged()
    {
        var actor = Guid.NewGuid();
        var issued = CreateIssuedOrder();
        issued.RecordReceiptProgress(allLinesFullyReceived: false, anyAccepted: true, actor, Now.AddHours(1));
        Assert.Equal(PurchaseOrderStatus.PartlyReceived, issued.Status);

        issued.RecordReceiptProgress(allLinesFullyReceived: false, anyAccepted: false, actor, Now.AddHours(2));
        Assert.Equal(PurchaseOrderStatus.Issued, issued.Status);

        var acknowledged = CreateIssuedOrder();
        acknowledged.Acknowledge(actor, Now.AddMinutes(5));
        acknowledged.RecordReceiptProgress(allLinesFullyReceived: true, anyAccepted: true, actor, Now.AddHours(1));
        Assert.Equal(PurchaseOrderStatus.Received, acknowledged.Status);

        acknowledged.RecordReceiptProgress(allLinesFullyReceived: false, anyAccepted: false, actor, Now.AddHours(2));
        Assert.Equal(PurchaseOrderStatus.Acknowledged, acknowledged.Status);
    }

    [Fact]
    public void InvoiceSettlement_RequiresEveryPayableInvoiceToBePaid()
    {
        var actor = Guid.NewGuid();
        var order = CreateIssuedOrder();
        order.MarkInvoiced(actor, Now.AddHours(1));

        // One of two invoices is paid: the order stays Invoiced.
        Assert.False(PurchaseOrder.AreAllInvoicesSettled([(100m, 100m), (50m, 0m)]));
        order.ApplyInvoiceSettlement(PurchaseOrder.AreAllInvoicesSettled([(100m, 100m), (50m, 0m)]), actor, Now.AddHours(2));
        Assert.Equal(PurchaseOrderStatus.Invoiced, order.Status);

        // Both invoices are paid: the order becomes Paid.
        var allSettled = PurchaseOrder.AreAllInvoicesSettled([(100m, 100m), (50m, 50m)]);
        Assert.True(allSettled);
        order.ApplyInvoiceSettlement(allSettled, actor, Now.AddHours(3));
        Assert.Equal(PurchaseOrderStatus.Paid, order.Status);

        // Reversing one invoice payment reverts the order to Invoiced.
        order.ApplyInvoiceSettlement(PurchaseOrder.AreAllInvoicesSettled([(100m, 100m), (50m, 25m)]), actor, Now.AddHours(4));
        Assert.Equal(PurchaseOrderStatus.Invoiced, order.Status);
        Assert.False(PurchaseOrder.AreAllInvoicesSettled([]));
    }

    [Fact]
    public void LineBalance_ReorderKeepsActivityWhenAnAmendmentReplacesTheLineId()
    {
        var balance = PurchaseOrderLineBalance.Create(TenantId.New(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, "EGP", 10m, 1000m, Now);
        balance.ApplyReceipt(4m, 400m, Now.AddHours(1));
        balance.ApplyInvoice(4m, 400m, Now.AddHours(2));
        balance.ApplyPayment(200m, Now.AddHours(3));

        var newLineId = Guid.NewGuid();
        balance.Reorder(newLineId, Guid.NewGuid(), 1, "EGP", 20m, 2000m, Now.AddHours(4));

        Assert.Equal(newLineId, balance.PurchaseOrderLineId);
        Assert.Equal(20m, balance.OrderedQty);
        Assert.Equal(2000m, balance.OrderedAmount);
        Assert.Equal(4m, balance.ReceivedQty);
        Assert.Equal(400m, balance.ReceivedAmount);
        Assert.Equal(4m, balance.InvoicedQty);
        Assert.Equal(400m, balance.InvoicedAmount);
        Assert.Equal(200m, balance.PaidAmount);
        Assert.True(balance.HasActivity);
    }

    [Fact]
    public async Task BalanceUpdater_AmendmentKeepsReceivedHistoryAndSyncsOrderedValues()
    {
        var context = new AsyncLocalTenantContext();
        var options = new DbContextOptionsBuilder<ProcurementDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new ProcurementDbContext(options, context);

        var actor = Guid.NewGuid();
        var wpId = Guid.NewGuid();
        var ccId = Guid.NewGuid();
        var order = CreateIssuedOrder();
        context.SetTenant(order.TenantId);
        db.PurchaseOrders.Add(order);
        await db.SaveChangesAsync();

        var updater = new PurchaseOrderBalanceUpdater(db);
        await updater.SyncOrderedAsync(order, Now, default);
        await db.SaveChangesAsync();

        var firstLine = order.CurrentVersion.Lines.Single();
        await updater.ApplyReceiptAsync(order, new Dictionary<Guid, decimal> { [firstLine.Id] = 4m }, Now.AddHours(1), default);
        await db.SaveChangesAsync();

        // Approve an amendment that raises the ordered quantity of the same line.
        var approvalId = Guid.NewGuid();
        order.CreateAmendment("quantity increase", actor, Now.AddHours(2));
        order.ReplaceAmendment(new PurchaseOrderVersionInput(
            firstLine.NeededByDate, "EGP", 1m, 0m, 0m, 0m,
            [new PurchaseOrderLineInput(null, null, null, "Cement", 20m, "BAG", 100m, 0m, 14m,
                wpId, ccId, firstLine.NeededByDate,
                [new PurchaseOrderDeliverySlotInput(firstLine.NeededByDate, 20m)])]),
            actor, Now.AddHours(2));
        order.SubmitForApproval(approvalId, actor, ProcurementBudgetDecision.WithinBudget, null, Now.AddHours(2));
        order.ApplyApprovalOutcome(approvalId, true, Guid.NewGuid(), null, Now.AddHours(3));
        order.DrainIntegrationEvents();

        await updater.SyncOrderedAsync(order, Now.AddHours(3), default);
        await db.SaveChangesAsync();

        var balances = await db.PurchaseOrderLineBalances.Where(item => item.PurchaseOrderId == order.Id).ToListAsync();
        var balance = Assert.Single(balances);
        Assert.Equal(1, balance.LineNo);
        Assert.Equal(order.CurrentVersion.Lines.Single().Id, balance.PurchaseOrderLineId);
        Assert.Equal(order.CurrentVersion.Id, balance.PurchaseOrderVersionId);
        Assert.Equal(20m, balance.OrderedQty);
        Assert.Equal(2000m, balance.OrderedAmount);
        Assert.Equal(4m, balance.ReceivedQty);
        Assert.Equal(400m, balance.ReceivedAmount);
    }

    [Fact]
    public void LineBalance_TracksReceiptInvoiceAndPaymentWithNonNegativeGuard()
    {
        var balance = PurchaseOrderLineBalance.Create(TenantId.New(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, "EGP", 10m, 1000m, Now);

        balance.ApplyReceipt(4m, 400m, Now.AddHours(1));
        Assert.Equal(4m, balance.ReceivedQty);
        Assert.Equal(400m, balance.ReceivedAmount);
        Assert.Equal(6m, balance.RemainingQty);

        balance.ApplyInvoice(10m, 1000m, Now.AddHours(2));
        balance.ApplyPayment(600m, Now.AddHours(3));
        Assert.Equal(10m, balance.InvoicedQty);
        Assert.Equal(1000m, balance.InvoicedAmount);
        Assert.Equal(600m, balance.PaidAmount);
        Assert.Equal(400m, balance.UnpaidAmount);

        balance.ApplyPayment(-600m, Now.AddHours(4));
        Assert.Equal(0m, balance.PaidAmount);

        var error = Assert.Throws<DomainRuleViolation>(() => balance.ApplyReceipt(-99m, -9900m, Now.AddHours(5)));
        Assert.Equal("procurement.po_balance_negative", error.Code);
    }

    [Fact]
    public void PdfRenderer_RendersArabicAndEnglishPurchaseOrders()
    {
        var order = CreateIssuedOrder();
        var details = ToDetails(order);
        var renderer = new PurchaseOrderPdfRenderer();

        var arabic = renderer.Render(details, "ar");
        var english = renderer.Render(details, "en");

        Assert.EndsWith("-ar.pdf", arabic.FileName);
        Assert.EndsWith("-en.pdf", english.FileName);
        Assert.True(arabic.Content.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(arabic.Content, 0, 4));
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(english.Content, 0, 4));
    }

    private static PurchaseOrderDetails ToDetails(PurchaseOrder order)
    {
        var version = order.CurrentVersion;
        var versionDetails = new PurchaseOrderVersionDetails(version.Id, version.VersionNo,
            version.Status.ToString().ToLowerInvariant(), version.OrderDate, version.Currency,
            version.PaymentTermsCode, version.CreditDays, version.FxRate, version.HeaderDiscountAmount,
            version.TransportAmount, version.TransportVatRatePct, version.SubtotalAmount, version.VatAmount,
            version.TotalAmount, version.BaseTotalAmount, version.OtherChargesAmount,
            version.BudgetDecision.ToString().ToLowerInvariant(), version.ChangeReason,
            version.ApprovedBy, version.ApprovedAt,
            version.Lines.Select(line => new PurchaseOrderLineDetails(line.Id, line.LineNo,
                line.PurchaseRequestLineId, line.QuoteLineId, line.MaterialId, line.Description,
                line.Quantity, line.UnitCode, line.UnitPrice, line.DiscountPct, line.VatRatePct,
                line.LineAmount, line.LineVatAmount, line.WorkPackageId, line.CostCodeId,
                line.NeededByDate, line.ReceiptRequired, line.LeadTimeDays,
                line.Schedule.Select(slot => new PurchaseOrderDeliverySlotDetails(slot.PlannedDate, slot.PlannedQuantity)).ToArray())).ToArray());
        return new PurchaseOrderDetails(order.Id, order.PoNumber, order.ProjectId, order.SupplierId,
            "manual", null, null, null, order.Status.ToString().ToLowerInvariant(), order.CurrentVersionNo,
            null, null, order.IssuedAt, order.IssuedBy, order.CancelReason, order.RowVersion, [versionDetails]);
    }
}
