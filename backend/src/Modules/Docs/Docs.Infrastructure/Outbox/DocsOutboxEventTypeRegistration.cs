using Construction.Docs.Contracts.Events;
using Construction.Messaging;

namespace Construction.Docs.Infrastructure.Outbox;

internal sealed class DocsOutboxEventTypeRegistration : IOutboxEventTypeRegistration
{
    public void RegisterEventTypes(IOutboxEventTypeRegistrar registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.RegisterEventType(DocumentRevisionApprovedV1.EventTypeName, typeof(DocumentRevisionApprovedV1));
    }
}
