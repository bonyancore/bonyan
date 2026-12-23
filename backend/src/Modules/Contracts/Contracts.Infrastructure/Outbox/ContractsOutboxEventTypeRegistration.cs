using Construction.Contracts.Contracts.Events;
using Construction.Messaging;

namespace Construction.Contracts.Infrastructure.Outbox;

public sealed class ContractsOutboxEventTypeRegistration : IOutboxEventTypeRegistration
{
    public void RegisterEventTypes(IOutboxEventTypeRegistrar registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.RegisterEventType("contracts.contract.signed.v1", typeof(ContractSignedV1));
        registry.RegisterEventType(PaymentApplicationSubmittedV1.EventTypeName, typeof(PaymentApplicationSubmittedV1));
        registry.RegisterEventType(PaymentApplicationCertifiedV1.EventTypeName, typeof(PaymentApplicationCertifiedV1));
        registry.RegisterEventType(PaymentApplicationCancelledV1.EventTypeName, typeof(PaymentApplicationCancelledV1));
        registry.RegisterEventType(RetentionReleasedV1.EventTypeName, typeof(RetentionReleasedV1));
        registry.RegisterEventType(GuaranteeExpiringV1.EventTypeName, typeof(GuaranteeExpiringV1));
        registry.RegisterEventType(VariationOrderApprovedV1.EventTypeName, typeof(VariationOrderApprovedV1));
    }
}
