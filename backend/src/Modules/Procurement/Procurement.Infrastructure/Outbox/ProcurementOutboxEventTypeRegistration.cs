using Construction.Messaging;
using Construction.Procurement.Contracts;
using Construction.Platform.Contracts;

namespace Construction.Procurement.Infrastructure.Outbox;

internal sealed class ProcurementOutboxEventTypeRegistration : IOutboxEventTypeRegistration
{
    public void RegisterEventTypes(IOutboxEventTypeRegistrar registry)
    {
        registry.RegisterEventType(ApprovalOutcomeEvent.ApprovedEventType, typeof(ApprovalOutcomeEvent));
        registry.RegisterEventType(ApprovalOutcomeEvent.RejectedEventType, typeof(ApprovalOutcomeEvent));
        registry.RegisterEventType(PurchaseRequestApprovedEvent.EventTypeName, typeof(PurchaseRequestApprovedEvent));
    }
}
