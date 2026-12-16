using Construction.Cash.Contracts.Events;
using Construction.Messaging;

namespace Construction.Cash.Infrastructure.Outbox;

/// <summary>
/// Registers Cash integration event payloads with the shared outbox dispatcher so subscribers
/// resolve the typed payload instead of raw JSON (mirrors CostOutboxEventTypeRegistration).
/// </summary>
internal sealed class CashOutboxEventTypeRegistration : IOutboxEventTypeRegistration
{
    public void RegisterEventTypes(IOutboxEventTypeRegistrar registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.RegisterEventType(ForecastRefreshedV1.EventTypeName, typeof(ForecastRefreshedV1));
        registry.RegisterEventType(ShortfallDetectedV1.EventTypeName, typeof(ShortfallDetectedV1));
    }
}
