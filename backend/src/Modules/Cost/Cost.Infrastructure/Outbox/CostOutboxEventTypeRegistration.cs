using Construction.Cost.Contracts.Events;
using Construction.Messaging;

namespace Construction.Cost.Infrastructure.Outbox;

/// <summary>
/// Registers the Cost integration event payloads with the shared outbox dispatcher, so a subscriber
/// resolves the typed payload instead of an untyped JSON document (CST-206).
/// </summary>
internal sealed class CostOutboxEventTypeRegistration : IOutboxEventTypeRegistration
{
    public void RegisterEventTypes(IOutboxEventTypeRegistrar registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        registry.RegisterEventType(BudgetApprovedV1.EventTypeName, typeof(BudgetApprovedV1));
        registry.RegisterEventType(BudgetRevisedV1.EventTypeName, typeof(BudgetRevisedV1));
    }
}
