using Construction.Contracts.Contracts.Events;
using Construction.Messaging;

namespace Construction.Contracts.Infrastructure.Outbox;

public sealed class ContractsOutboxEventTypeRegistration : IOutboxEventTypeRegistration
{
    public void RegisterEventTypes(IOutboxEventTypeRegistrar registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.RegisterEventType("contracts.contract.signed.v1", typeof(ContractSignedV1));
    }
}
