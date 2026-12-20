using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Contracts.Contracts.Events;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// Consumes <c>contracts.payment_application.certified.v1</c> and creates a receivable for the
/// certified payable amount, so the client certification feeds the cash forecast (G14).
/// </summary>
public sealed class PaymentApplicationCertifiedCashConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<PaymentApplicationCertifiedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    public override string ConsumerName => "cash.contracts_payment_application_certified";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<PaymentApplicationCertifiedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var evt = envelope.Payload;
        if (evt.CertifiedPayable <= 0m)
            return;

        await using var session = await PayableConsumerSession.OpenAsync(
            scopeFactory, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var existing = await session.Receivables.FindBySourceAsync(
            envelope.TenantId, evt.ApplicationId, "payment_application", cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return;

        var actorId = SupplierInvoiceMatchedConsumer.SystemActorId;
        var receivable = Receivable.Create(
            tenantId: envelope.TenantId,
            projectId: evt.ProjectId,
            sourceType: "payment_application",
            sourceId: evt.ApplicationId,
            sourceVersion: 1,
            expectedDate: evt.DueDate,
            amountBase: evt.CertifiedPayable,
            currency: evt.Currency,
            probabilityPct: 100,
            createdBy: actorId,
            clock: clock,
            notes: $"Certified application {evt.ApplicationId}: {evt.CertifiedPayable}",
            sourceParentId: evt.ContractId);

        await session.Dirty.MarkDirtyAsync(
            envelope.TenantId, evt.ProjectId, ForecastDirtyReasons.ReceivableCreated,
            clock.UtcNow, cancellationToken).ConfigureAwait(false);
        await session.Receivables.AddAsync(receivable, cancellationToken).ConfigureAwait(false);
    }
}