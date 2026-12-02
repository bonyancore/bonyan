using Construction.Core.Contracts.Events;
using Construction.Messaging;

namespace Construction.Core.Infrastructure.Outbox;

internal sealed class CoreOutboxEventTypeRegistration : IOutboxEventTypeRegistration
{
    public void RegisterEventTypes(IOutboxEventTypeRegistrar registry)
    {
        registry.RegisterEventType("core.project.created.v1", typeof(ProjectCreatedV1));
        registry.RegisterEventType("core.work_package.created.v1", typeof(WorkPackageCreatedV1));
    }
}
