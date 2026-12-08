using Construction.Messaging;
using Construction.Planning.Contracts.Events;

namespace Construction.Planning.Infrastructure.Outbox;

internal sealed class PlanningOutboxEventTypeRegistration : IOutboxEventTypeRegistration
{
    public void RegisterEventTypes(IOutboxEventTypeRegistrar registry)
    {
        registry.RegisterEventType(ProgressVerifiedV1.EventTypeName, typeof(ProgressVerifiedV1));
        registry.RegisterEventType(SiteRequestConfirmedV1.EventTypeName, typeof(SiteRequestConfirmedV1));
        registry.RegisterEventType(DailyReportSubmittedV1.EventTypeName, typeof(DailyReportSubmittedV1));
    }
}
