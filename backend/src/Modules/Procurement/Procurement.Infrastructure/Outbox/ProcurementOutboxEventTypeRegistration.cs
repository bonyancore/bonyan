using Construction.Messaging;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Events;
using Construction.Platform.Contracts;

namespace Construction.Procurement.Infrastructure.Outbox;

internal sealed class ProcurementOutboxEventTypeRegistration : IOutboxEventTypeRegistration
{
    public void RegisterEventTypes(IOutboxEventTypeRegistrar registry)
    {
        registry.RegisterEventType(ApprovalOutcomeEvent.ApprovedEventType, typeof(ApprovalOutcomeEvent));
        registry.RegisterEventType(ApprovalOutcomeEvent.RejectedEventType, typeof(ApprovalOutcomeEvent));
        registry.RegisterEventType(PurchaseRequestApprovedEvent.EventTypeName, typeof(PurchaseRequestApprovedEvent));
        registry.RegisterEventType(PurchaseRequestCancelledV1.EventTypeName, typeof(PurchaseRequestCancelledV1));
        registry.RegisterEventType(PurchaseOrderIssuedV1.EventTypeName, typeof(PurchaseOrderIssuedV1));
        registry.RegisterEventType(PurchaseOrderChangedV1.EventTypeName, typeof(PurchaseOrderChangedV1));
        registry.RegisterEventType(PurchaseOrderCancelledV1.EventTypeName, typeof(PurchaseOrderCancelledV1));
        registry.RegisterEventType(GoodsReceiptPostedV1.EventTypeName, typeof(GoodsReceiptPostedV1));
        registry.RegisterEventType(GoodsReceiptReversedV1.EventTypeName, typeof(GoodsReceiptReversedV1));
        registry.RegisterEventType(ReturnNotePostedV1.EventTypeName, typeof(ReturnNotePostedV1));
        registry.RegisterEventType(ReturnNoteCancelledV1.EventTypeName, typeof(ReturnNoteCancelledV1));
        registry.RegisterEventType(SupplierInvoiceRegisteredV1.EventTypeName, typeof(SupplierInvoiceRegisteredV1));
        registry.RegisterEventType("procurement.supplier_invoice.registered.v1", typeof(SupplierInvoiceRegisteredV1));
        registry.RegisterEventType(SupplierInvoicePostedV1.EventTypeName, typeof(SupplierInvoicePostedV1));
        registry.RegisterEventType(SupplierInvoiceDisputedV1.EventTypeName, typeof(SupplierInvoiceDisputedV1));
        registry.RegisterEventType("procurement.supplier_invoice.disputed.v1", typeof(SupplierInvoiceDisputedV1));
        registry.RegisterEventType(SupplierInvoiceMatchedV1.EventTypeName, typeof(SupplierInvoiceMatchedV1));
        registry.RegisterEventType("procurement.supplier_invoice.matched.v1", typeof(SupplierInvoiceMatchedV1));
        registry.RegisterEventType(PaymentScheduledV1.EventTypeName, typeof(PaymentScheduledV1));
        registry.RegisterEventType(PaymentExecutedV1.EventTypeName, typeof(PaymentExecutedV1));
    }
}
