using System.Globalization;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.Logging;

namespace Construction.Procurement.Infrastructure.Notifications;

/// <summary>
/// Emits Procurement notifications for the integration events that already exist. The Platform
/// gateway resolves recipients from tenant RBAC and enqueues one idempotent intent per event.
/// </summary>
internal static class ProcurementNotification
{
    public const string ModuleCode = "procurement";

    public static Task SendAsync(
        INotificationProducerGateway gateway,
        Guid eventId,
        Guid tenantId,
        string templateCode,
        string permissionCode,
        IReadOnlyDictionary<string, object?> parameters,
        string link,
        string entityType,
        Guid entityId,
        Guid? projectId,
        string priority = "normal",
        CancellationToken cancellationToken = default)
    {
        var discriminator = eventId == Guid.Empty ? entityId.ToString("N") : eventId.ToString("N");
        return gateway.EnqueueByPermissionAsync(
            new NotificationProducerRequest(
                TenantId: tenantId,
                ModuleCode: ModuleCode,
                TemplateCode: templateCode,
                Discriminator: discriminator,
                PermissionCode: permissionCode,
                Parameters: parameters,
                Link: link,
                EntityType: entityType,
                EntityId: entityId,
                ProjectId: projectId is { } value && value != Guid.Empty ? value : null,
                Priority: priority,
                DedupeKey: $"{templateCode}:{entityId:N}:{discriminator}"),
            cancellationToken);
    }

    public static string FormatDate(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

public sealed class PurchaseOrderIssuedNotificationHandler(
    INotificationProducerGateway gateway,
    ILogger<PurchaseOrderIssuedNotificationHandler> logger) : IEventHandler<PurchaseOrderIssuedV1>
{
    public const string TemplateCode = "prc.purchase_order.issued";

    public string ModuleCode => ProcurementNotification.ModuleCode;

    public async Task HandleAsync(
        EventEnvelope<PurchaseOrderIssuedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty)
        {
            logger.LogWarning("Skipping purchase order issued notification for event {EventId}.", envelope.EventId);
            return;
        }

        await ProcurementNotification.SendAsync(
            gateway,
            envelope.EventId,
            envelope.TenantId,
            TemplateCode,
            PurchaseOrderPermissions.View,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["number"] = payload.PoNumber,
                ["amount"] = payload.TotalAmount,
                ["currency"] = payload.Currency
            },
            $"/procurement/purchase-orders/{payload.PoId}",
            "purchase_order",
            payload.PoId,
            payload.ProjectId == Guid.Empty ? envelope.ProjectId : payload.ProjectId,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

public sealed class PurchaseOrderChangedNotificationHandler(
    INotificationProducerGateway gateway,
    ILogger<PurchaseOrderChangedNotificationHandler> logger) : IEventHandler<PurchaseOrderChangedV1>
{
    public const string TemplateCode = "prc.purchase_order.changed";

    public string ModuleCode => ProcurementNotification.ModuleCode;

    public async Task HandleAsync(
        EventEnvelope<PurchaseOrderChangedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty)
        {
            logger.LogWarning("Skipping purchase order changed notification for event {EventId}.", envelope.EventId);
            return;
        }

        await ProcurementNotification.SendAsync(
            gateway,
            envelope.EventId,
            envelope.TenantId,
            TemplateCode,
            PurchaseOrderPermissions.View,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["kind"] = payload.Kind,
                ["version"] = payload.VersionNo
            },
            $"/procurement/purchase-orders/{payload.PoId}",
            "purchase_order",
            payload.PoId,
            envelope.ProjectId,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

public sealed class PurchaseRequestApprovedNotificationHandler(
    INotificationProducerGateway gateway,
    ILogger<PurchaseRequestApprovedNotificationHandler> logger) : IEventHandler<PurchaseRequestApprovedEvent>
{
    public const string TemplateCode = "prc.purchase_request.approved";

    public string ModuleCode => ProcurementNotification.ModuleCode;

    public async Task HandleAsync(
        EventEnvelope<PurchaseRequestApprovedEvent> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty)
        {
            logger.LogWarning("Skipping purchase request approved notification for event {EventId}.", envelope.EventId);
            return;
        }

        await ProcurementNotification.SendAsync(
            gateway,
            envelope.EventId,
            envelope.TenantId,
            TemplateCode,
            PurchaseRequestPermissions.View,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["number"] = payload.PrNumber
            },
            $"/procurement/purchase-requests/{payload.Id}",
            "purchase_request",
            payload.Id,
            payload.ProjectId == Guid.Empty ? envelope.ProjectId : payload.ProjectId,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

public sealed class PurchaseRequestCancelledNotificationHandler(
    INotificationProducerGateway gateway,
    ILogger<PurchaseRequestCancelledNotificationHandler> logger) : IEventHandler<PurchaseRequestCancelledV1>
{
    public const string TemplateCode = "prc.purchase_request.cancelled";

    public string ModuleCode => ProcurementNotification.ModuleCode;

    public async Task HandleAsync(
        EventEnvelope<PurchaseRequestCancelledV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty)
        {
            logger.LogWarning("Skipping purchase request cancelled notification for event {EventId}.", envelope.EventId);
            return;
        }

        await ProcurementNotification.SendAsync(
            gateway,
            envelope.EventId,
            envelope.TenantId,
            TemplateCode,
            PurchaseRequestPermissions.View,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["number"] = payload.PrNumber
            },
            $"/procurement/purchase-requests/{payload.RequestId}",
            "purchase_request",
            payload.RequestId,
            payload.ProjectId == Guid.Empty ? envelope.ProjectId : payload.ProjectId,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SupplierInvoiceDisputedNotificationHandler(
    INotificationProducerGateway gateway,
    ILogger<SupplierInvoiceDisputedNotificationHandler> logger) : IEventHandler<SupplierInvoiceDisputedV1>
{
    public const string TemplateCode = "prc.supplier_invoice.disputed";

    public string ModuleCode => ProcurementNotification.ModuleCode;

    public async Task HandleAsync(
        EventEnvelope<SupplierInvoiceDisputedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty)
        {
            logger.LogWarning("Skipping supplier invoice disputed notification for event {EventId}.", envelope.EventId);
            return;
        }

        await ProcurementNotification.SendAsync(
            gateway,
            envelope.EventId,
            envelope.TenantId,
            TemplateCode,
            SupplierInvoicePermissions.View,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["number"] = payload.InvoiceNumber ?? payload.SupplierInvoiceNumber,
                ["reason"] = payload.Reason
            },
            $"/procurement/supplier-invoices/{payload.SupplierInvoiceId}",
            "supplier_invoice",
            payload.SupplierInvoiceId,
            payload.ProjectId == Guid.Empty ? envelope.ProjectId : payload.ProjectId,
            priority: "high",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SupplierInvoicePostedNotificationHandler(
    INotificationProducerGateway gateway,
    ILogger<SupplierInvoicePostedNotificationHandler> logger) : IEventHandler<SupplierInvoicePostedV1>
{
    public const string TemplateCode = "prc.supplier_invoice.posted";

    public string ModuleCode => ProcurementNotification.ModuleCode;

    public async Task HandleAsync(
        EventEnvelope<SupplierInvoicePostedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty)
        {
            logger.LogWarning("Skipping supplier invoice posted notification for event {EventId}.", envelope.EventId);
            return;
        }

        await ProcurementNotification.SendAsync(
            gateway,
            envelope.EventId,
            envelope.TenantId,
            TemplateCode,
            SupplierInvoicePermissions.View,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["number"] = payload.InvoiceNumber,
                ["amount"] = payload.TotalAmount,
                ["currency"] = payload.Currency,
                ["dueDate"] = ProcurementNotification.FormatDate(payload.DueDate)
            },
            $"/procurement/supplier-invoices/{payload.SupplierInvoiceId}",
            "supplier_invoice",
            payload.SupplierInvoiceId,
            payload.ProjectId == Guid.Empty ? envelope.ProjectId : payload.ProjectId,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

public sealed class PaymentScheduledNotificationHandler(
    INotificationProducerGateway gateway,
    ILogger<PaymentScheduledNotificationHandler> logger) : IEventHandler<PaymentScheduledV1>
{
    public const string TemplateCode = "prc.payment_scheduled";

    public string ModuleCode => ProcurementNotification.ModuleCode;

    public async Task HandleAsync(
        EventEnvelope<PaymentScheduledV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty)
        {
            logger.LogWarning("Skipping payment scheduled notification for event {EventId}.", envelope.EventId);
            return;
        }

        var projectId = payload.ProjectId is { } payloadProjectId && payloadProjectId != Guid.Empty
            ? payloadProjectId
            : envelope.ProjectId;

        await ProcurementNotification.SendAsync(
            gateway,
            envelope.EventId,
            envelope.TenantId,
            TemplateCode,
            PaymentBatchPermissions.View,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["paymentNumber"] = payload.PaymentNumber,
                ["date"] = ProcurementNotification.FormatDate(payload.ScheduledDate),
                ["amount"] = payload.Amount,
                ["currency"] = payload.Currency
            },
            $"/procurement/payment-batches/{payload.BatchId}",
            "payment_batch",
            payload.BatchId,
            projectId,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

public sealed class GoodsReceiptPostedNotificationHandler(
    INotificationProducerGateway gateway,
    ILogger<GoodsReceiptPostedNotificationHandler> logger) : IEventHandler<GoodsReceiptPostedV1>
{
    public const string TemplateCode = "prc.goods_receipt.posted";

    public string ModuleCode => ProcurementNotification.ModuleCode;

    public async Task HandleAsync(
        EventEnvelope<GoodsReceiptPostedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty)
        {
            logger.LogWarning("Skipping goods receipt posted notification for event {EventId}.", envelope.EventId);
            return;
        }

        await ProcurementNotification.SendAsync(
            gateway,
            envelope.EventId,
            envelope.TenantId,
            TemplateCode,
            GoodsReceiptPermissions.View,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["number"] = payload.GrnNumber,
                ["date"] = ProcurementNotification.FormatDate(payload.ReceiptDate),
                ["amount"] = payload.AcceptedAmount
            },
            $"/procurement/goods-receipts/{payload.GoodsReceiptId}",
            "goods_receipt",
            payload.GoodsReceiptId,
            payload.ProjectId == Guid.Empty ? envelope.ProjectId : payload.ProjectId,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
