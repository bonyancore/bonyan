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
        registry.RegisterEventType(PurchaseOrderIssuedV1.EventTypeName, typeof(PurchaseOrderIssuedV1));
        registry.RegisterEventType(PurchaseOrderChangedV1.EventTypeName, typeof(PurchaseOrderChangedV1));
        registry.RegisterEventType(PurchaseOrderCancelledV1.EventTypeName, typeof(PurchaseOrderCancelledV1));
    }
}
