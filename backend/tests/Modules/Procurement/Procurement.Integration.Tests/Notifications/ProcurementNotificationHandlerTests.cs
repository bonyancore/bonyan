using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Infrastructure.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Construction.Procurement.Integration.Tests.Notifications;

/// <summary>
/// Verifies that every Procurement notification producer supplies exact destination metadata
/// (template, entity, project, link, permission, priority) and skips empty events.
/// </summary>
public sealed class ProcurementNotificationHandlerTests
{
    private static readonly Guid Tenant = Guid.Parse("8a111111-1111-7111-8111-111111111111");
    private static readonly Guid Project = Guid.Parse("8a222222-2222-7222-8222-222222222222");
    private static readonly Guid OtherProject = Guid.Parse("8a333333-3333-7333-8333-333333333333");
    private static readonly Guid EntityId = Guid.Parse("8a444444-4444-7444-8444-444444444444");

    [Fact]
    public async Task Purchase_order_issued_uses_the_payload_project_and_exact_po_destination()
    {
        var gateway = new RecordingGateway();
        var handler = new PurchaseOrderIssuedNotificationHandler(
            gateway, NullLogger<PurchaseOrderIssuedNotificationHandler>.Instance);

        await handler.HandleAsync(Envelope(
            new PurchaseOrderIssuedV1(
                EntityId, "PO-2026-0001", 1, Project, Guid.NewGuid(), FixedNow,
                new DateOnly(2026, 12, 1), null, 30, 12_500.5m, 12_500.5m, "EGP", 1m, []),
            projectId: OtherProject));

        var request = Assert.Single(gateway.Requests);
        Assert.Equal("prc.purchase_order.issued", request.TemplateCode);
        Assert.Equal("procurement", request.ModuleCode);
        Assert.Equal("purchase_order", request.EntityType);
        Assert.Equal(EntityId, request.EntityId);
        Assert.Equal(Project, request.ProjectId);
        Assert.Equal($"/procurement/purchase-orders/{EntityId}", request.Link);
        Assert.Equal(PurchaseOrderPermissions.View, request.PermissionCode);
        Assert.Equal("normal", request.Priority);
        Assert.Equal("PO-2026-0001", request.Parameters["number"]);
        Assert.Equal(12_500.5m, request.Parameters["amount"]);
        Assert.Equal("EGP", request.Parameters["currency"]);
        Assert.Equal(Tenant, request.TenantId);
        Assert.Contains(EntityId.ToString("N"), request.DedupeKey, StringComparison.Ordinal);

        // Empty payload project falls back to the envelope project.
        await handler.HandleAsync(Envelope(
            new PurchaseOrderIssuedV1(
                EntityId, "PO-2026-0001", 1, Guid.Empty, Guid.NewGuid(), FixedNow,
                new DateOnly(2026, 12, 1), null, 30, 10m, 10m, "EGP", 1m, []),
            projectId: Project));
        Assert.Equal(Project, gateway.Requests[1].ProjectId);
    }

    [Fact]
    public async Task Purchase_order_changed_carries_kind_version_and_envelope_project()
    {
        var gateway = new RecordingGateway();
        var handler = new PurchaseOrderChangedNotificationHandler(
            gateway, NullLogger<PurchaseOrderChangedNotificationHandler>.Instance);

        await handler.HandleAsync(Envelope(
            new PurchaseOrderChangedV1(EntityId, 3, 2, "amendment", "quantity change", 100m, []),
            projectId: Project));

        var request = Assert.Single(gateway.Requests);
        Assert.Equal("prc.purchase_order.changed", request.TemplateCode);
        Assert.Equal("purchase_order", request.EntityType);
        Assert.Equal(EntityId, request.EntityId);
        Assert.Equal(Project, request.ProjectId);
        Assert.Equal($"/procurement/purchase-orders/{EntityId}", request.Link);
        Assert.Equal(PurchaseOrderPermissions.View, request.PermissionCode);
        Assert.Equal("amendment", request.Parameters["kind"]);
        Assert.Equal(3, request.Parameters["version"]);
    }

    [Fact]
    public async Task Purchase_request_approved_and_cancelled_target_the_exact_request()
    {
        var gateway = new RecordingGateway();
        var approved = new PurchaseRequestApprovedNotificationHandler(
            gateway, NullLogger<PurchaseRequestApprovedNotificationHandler>.Instance);
        var cancelled = new PurchaseRequestCancelledNotificationHandler(
            gateway, NullLogger<PurchaseRequestCancelledNotificationHandler>.Instance);

        await approved.HandleAsync(Envelope(
            new PurchaseRequestApprovedEvent(EntityId, "PR-2026-0001", Project, []),
            projectId: OtherProject));
        await cancelled.HandleAsync(Envelope(
            new PurchaseRequestCancelledV1(EntityId, "PR-2026-0002", Guid.Empty, "no budget"),
            projectId: Project));

        var approvedRequest = gateway.Requests[0];
        Assert.Equal("prc.purchase_request.approved", approvedRequest.TemplateCode);
        Assert.Equal("purchase_request", approvedRequest.EntityType);
        Assert.Equal(EntityId, approvedRequest.EntityId);
        Assert.Equal(Project, approvedRequest.ProjectId);
        Assert.Equal($"/procurement/purchase-requests/{EntityId}", approvedRequest.Link);
        Assert.Equal(PurchaseRequestPermissions.View, approvedRequest.PermissionCode);
        Assert.Equal("PR-2026-0001", approvedRequest.Parameters["number"]);

        var cancelledRequest = gateway.Requests[1];
        Assert.Equal("prc.purchase_request.cancelled", cancelledRequest.TemplateCode);
        Assert.Equal("purchase_request", cancelledRequest.EntityType);
        Assert.Equal(EntityId, cancelledRequest.EntityId);
        Assert.Equal(Project, cancelledRequest.ProjectId);
        Assert.Equal($"/procurement/purchase-requests/{EntityId}", cancelledRequest.Link);
        Assert.Equal("PR-2026-0002", cancelledRequest.Parameters["number"]);
    }

    [Fact]
    public async Task Supplier_invoice_disputed_is_high_priority_and_uses_the_supplier_invoice_destination()
    {
        var gateway = new RecordingGateway();
        var handler = new SupplierInvoiceDisputedNotificationHandler(
            gateway, NullLogger<SupplierInvoiceDisputedNotificationHandler>.Instance);

        await handler.HandleAsync(Envelope(
            new SupplierInvoiceDisputedV1(
                EntityId, null, "SUP-INV-77", Project, Guid.NewGuid(), EntityId,
                5_000m, "EGP", "quantity mismatch"),
            projectId: OtherProject));

        var request = Assert.Single(gateway.Requests);
        Assert.Equal("prc.supplier_invoice.disputed", request.TemplateCode);
        Assert.Equal("supplier_invoice", request.EntityType);
        Assert.Equal(EntityId, request.EntityId);
        Assert.Equal(Project, request.ProjectId);
        Assert.Equal($"/procurement/supplier-invoices/{EntityId}", request.Link);
        Assert.Equal(SupplierInvoicePermissions.View, request.PermissionCode);
        Assert.Equal("high", request.Priority);
        Assert.Equal("SUP-INV-77", request.Parameters["number"]);
        Assert.Equal("quantity mismatch", request.Parameters["reason"]);
    }

    [Fact]
    public async Task Supplier_invoice_posted_formats_the_due_date()
    {
        var gateway = new RecordingGateway();
        var handler = new SupplierInvoicePostedNotificationHandler(
            gateway, NullLogger<SupplierInvoicePostedNotificationHandler>.Instance);

        await handler.HandleAsync(Envelope(
            new SupplierInvoicePostedV1(
                EntityId, "INV-2026-0042", Project, Guid.NewGuid(), Guid.NewGuid(),
                9_000m, "EGP", new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 15)),
            projectId: null));

        var request = Assert.Single(gateway.Requests);
        Assert.Equal("prc.supplier_invoice.posted", request.TemplateCode);
        Assert.Equal("supplier_invoice", request.EntityType);
        Assert.Equal(EntityId, request.EntityId);
        Assert.Equal(Project, request.ProjectId);
        Assert.Equal($"/procurement/supplier-invoices/{EntityId}", request.Link);
        Assert.Equal("INV-2026-0042", request.Parameters["number"]);
        Assert.Equal("2027-01-15", request.Parameters["dueDate"]);
    }

    [Fact]
    public async Task Payment_scheduled_targets_the_payment_batch_and_falls_back_to_the_envelope_project()
    {
        var gateway = new RecordingGateway();
        var handler = new PaymentScheduledNotificationHandler(
            gateway, NullLogger<PaymentScheduledNotificationHandler>.Instance);

        await handler.HandleAsync(Envelope(
            new PaymentScheduledV1(
                EntityId, Guid.NewGuid(), "PAY-2026-0001", Guid.NewGuid(), null,
                new DateOnly(2026, 12, 20), 3_000m, "EGP", []),
            projectId: Project));

        var request = Assert.Single(gateway.Requests);
        Assert.Equal("prc.payment_scheduled", request.TemplateCode);
        Assert.Equal("payment_batch", request.EntityType);
        Assert.Equal(EntityId, request.EntityId);
        Assert.Equal(Project, request.ProjectId);
        Assert.Equal($"/procurement/payment-batches/{EntityId}", request.Link);
        Assert.Equal(PaymentBatchPermissions.View, request.PermissionCode);
        Assert.Equal("PAY-2026-0001", request.Parameters["paymentNumber"]);
        Assert.Equal("2026-12-20", request.Parameters["date"]);
    }

    [Fact]
    public async Task Goods_receipt_posted_targets_the_exact_receipt()
    {
        var gateway = new RecordingGateway();
        var handler = new GoodsReceiptPostedNotificationHandler(
            gateway, NullLogger<GoodsReceiptPostedNotificationHandler>.Instance);

        await handler.HandleAsync(Envelope(
            new GoodsReceiptPostedV1(
                EntityId, "GRN-2026-0009", Guid.NewGuid(), Project, Guid.NewGuid(),
                new DateOnly(2026, 12, 3), 7_500m, []),
            projectId: OtherProject));

        var request = Assert.Single(gateway.Requests);
        Assert.Equal("prc.goods_receipt.posted", request.TemplateCode);
        Assert.Equal("goods_receipt", request.EntityType);
        Assert.Equal(EntityId, request.EntityId);
        Assert.Equal(Project, request.ProjectId);
        Assert.Equal($"/procurement/goods-receipts/{EntityId}", request.Link);
        Assert.Equal(GoodsReceiptPermissions.View, request.PermissionCode);
        Assert.Equal("GRN-2026-0009", request.Parameters["number"]);
        Assert.Equal("2026-12-03", request.Parameters["date"]);
        Assert.Equal(7_500m, request.Parameters["amount"]);
    }

    [Fact]
    public async Task Handlers_skip_events_without_a_tenant_or_payload()
    {
        var gateway = new RecordingGateway();
        var issued = new PurchaseOrderIssuedNotificationHandler(
            gateway, NullLogger<PurchaseOrderIssuedNotificationHandler>.Instance);
        var disputed = new SupplierInvoiceDisputedNotificationHandler(
            gateway, NullLogger<SupplierInvoiceDisputedNotificationHandler>.Instance);

        await issued.HandleAsync(new EventEnvelope<PurchaseOrderIssuedV1>(
            Guid.CreateVersion7(), PurchaseOrderIssuedV1.EventTypeName, FixedNow,
            Guid.Empty, Project, null, Guid.CreateVersion7(), null,
            new PurchaseOrderIssuedV1(
                EntityId, "PO-1", 1, Project, Guid.NewGuid(), FixedNow,
                new DateOnly(2026, 12, 1), null, 0, 1m, 1m, "EGP", 1m, [])));
        await disputed.HandleAsync(new EventEnvelope<SupplierInvoiceDisputedV1>(
            Guid.CreateVersion7(), SupplierInvoiceDisputedV1.EventTypeName, FixedNow,
            Tenant, Project, null, Guid.CreateVersion7(), null, null!));

        Assert.Empty(gateway.Requests);
    }

    private static readonly DateTimeOffset FixedNow = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    private static EventEnvelope<T> Envelope<T>(T payload, Guid? projectId) => new(
        Guid.CreateVersion7(), typeof(T).Name, FixedNow,
        Tenant, projectId, Guid.CreateVersion7(), Guid.CreateVersion7(), null, payload);

    private sealed class RecordingGateway : INotificationProducerGateway
    {
        public List<NotificationProducerRequest> Requests { get; } = [];

        public Task EnqueueByPermissionAsync(
            NotificationProducerRequest request,
            CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.CompletedTask;
        }
    }
}
