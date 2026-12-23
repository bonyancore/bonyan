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
        registry.RegisterEventType("core.party.unblocked.v1", typeof(PartyUnblockedV1));
        registry.RegisterEventType("core.party.merged.v1", typeof(PartyMergedV1));
        registry.RegisterEventType("core.party.bank_account_verified.v1", typeof(PartyBankAccountVerifiedV1));
        registry.RegisterEventType("core.cost_code.created.v1", typeof(CostCodeCreatedV1));
        registry.RegisterEventType("core.cost_code.updated.v1", typeof(CostCodeUpdatedV1));
        registry.RegisterEventType("core.project.created.v1", typeof(ProjectCreatedV1));
        registry.RegisterEventType("core.project.activated.v1", typeof(ProjectActivatedV1));
        registry.RegisterEventType("core.project.closed.v1", typeof(ProjectClosedV1));
        registry.RegisterEventType("core.project.status_changed.v1", typeof(ProjectStatusChangedV1));
        registry.RegisterEventType("core.work_package.created.v1", typeof(WorkPackageCreatedV1));
        registry.RegisterEventType("core.work_package.updated.v1", typeof(WorkPackageUpdatedV1));
        registry.RegisterEventType("core.work_package.archived.v1", typeof(WorkPackageArchivedV1));
        registry.RegisterEventType("core.material.created.v1", typeof(MaterialCreatedV1));
        registry.RegisterEventType("core.material.updated.v1", typeof(MaterialUpdatedV1));
        registry.RegisterEventType("core.material.merged.v1", typeof(MaterialMergedV1));
        registry.RegisterEventType("core.fiscal_year.created.v1", typeof(FiscalYearCreatedV1));
    }
}
