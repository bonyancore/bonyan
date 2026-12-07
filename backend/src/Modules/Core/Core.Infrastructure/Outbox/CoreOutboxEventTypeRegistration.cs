using Construction.Core.Contracts.Events;
using Construction.Messaging;

namespace Construction.Core.Infrastructure.Outbox;

internal sealed class CoreOutboxEventTypeRegistration : IOutboxEventTypeRegistration
{
    public void RegisterEventTypes(IOutboxEventTypeRegistrar registry)
    {
        registry.RegisterEventType("core.party.created.v1", typeof(PartyCreatedV1));
        registry.RegisterEventType("core.party.updated.v1", typeof(PartyUpdatedV1));
        registry.RegisterEventType("core.party.blocked.v1", typeof(PartyBlockedV1));
        registry.RegisterEventType("core.party.bank_account_verified.v1", typeof(PartyBankAccountVerifiedV1));
        registry.RegisterEventType("core.project.created.v1", typeof(ProjectCreatedV1));
        registry.RegisterEventType("core.work_package.created.v1", typeof(WorkPackageCreatedV1));
        registry.RegisterEventType("core.material.created.v1", typeof(MaterialCreatedV1));
        registry.RegisterEventType("core.material.updated.v1", typeof(MaterialUpdatedV1));
        registry.RegisterEventType("core.material.merged.v1", typeof(MaterialMergedV1));
    }
}
