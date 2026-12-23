using Construction.Messaging;
using Construction.Planning.Contracts.Events;

namespace Construction.Planning.Infrastructure.Outbox;

internal sealed class PlanningOutboxEventTypeRegistration : IOutboxEventTypeRegistration
{
    public void RegisterEventTypes(IOutboxEventTypeRegistrar registry)
    {
        registry.RegisterEventType(ProgressRecordedV1.EventTypeName, typeof(ProgressRecordedV1));
        registry.RegisterEventType(ProgressVerifiedV1.EventTypeName, typeof(ProgressVerifiedV1));
        registry.RegisterEventType(ScheduleBaselinedV1.EventTypeName, typeof(ScheduleBaselinedV1));
        registry.RegisterEventType(ScheduleRevisedV1.EventTypeName, typeof(ScheduleRevisedV1));
        registry.RegisterEventType(SiteRequestConfirmedV1.EventTypeName, typeof(SiteRequestConfirmedV1));
        registry.RegisterEventType(SiteRequestCompletedV1.EventTypeName, typeof(SiteRequestCompletedV1));
        registry.RegisterEventType(SiteRequestCancelledV1.EventTypeName, typeof(SiteRequestCancelledV1));
        registry.RegisterEventType(DailyReportSubmittedV1.EventTypeName, typeof(DailyReportSubmittedV1));
    }
}
