using Construction.Messaging;
using Construction.Platform.Contracts;

namespace Construction.Platform.Infrastructure.Approvals;

/// <summary>
/// PLT-216b: registers approval integration event payloads with the shared outbox dispatcher.
/// </summary>
public sealed class ApprovalOutboxEventTypeRegistration : IOutboxEventTypeRegistration
{
    public void RegisterEventTypes(IOutboxEventTypeRegistrar registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.RegisterEventType(ApprovalRequestedEventV1.EventTypeName, typeof(ApprovalRequestedEventV1));
        registry.RegisterEventType(ApprovalOutcomeEvent.ApprovedEventType, typeof(ApprovalOutcomeEvent));
        registry.RegisterEventType(ApprovalOutcomeEvent.RejectedEventType, typeof(ApprovalOutcomeEvent));
        registry.RegisterEventType(ApprovalOutcomeEvent.ReturnedEventType, typeof(ApprovalOutcomeEvent));
        registry.RegisterEventType(ApprovalOutcomeEvent.CancelledEventType, typeof(ApprovalOutcomeEvent));
        registry.RegisterEventType(ApprovalOverdueEventV1.EventTypeName, typeof(ApprovalOverdueEventV1));
    }
}
