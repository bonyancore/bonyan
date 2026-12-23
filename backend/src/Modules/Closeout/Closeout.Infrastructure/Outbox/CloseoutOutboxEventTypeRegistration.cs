using Construction.Closeout.Contracts.Events;
using Construction.Messaging;

namespace Construction.Closeout.Infrastructure.Outbox;

internal sealed class CloseoutOutboxEventTypeRegistration : IOutboxEventTypeRegistration
{
    public void RegisterEventTypes(IOutboxEventTypeRegistrar registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.RegisterEventType(CloseoutPunchItemRaisedV1.EventTypeName, typeof(CloseoutPunchItemRaisedV1));
        registry.RegisterEventType(CloseoutPunchItemClosedV1.EventTypeName, typeof(CloseoutPunchItemClosedV1));
        registry.RegisterEventType(CloseoutHandoverCompletedEventV1.EventTypeName, typeof(CloseoutHandoverCompletedEventV1));
    }
}
