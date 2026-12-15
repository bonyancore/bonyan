using Construction.Cash.Contracts;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// CSH-201: Consumes <c>procurement.invoice.disputed.v1</c> and freezes the payable with
/// status <c>disputed</c> so it is removed from the forecast and proposals (Spec 10 §6.3 BR-CSH-21).
/// A later matched event restores the previous status through <see cref="SupplierInvoiceMatchedConsumer"/>.
/// </summary>
public sealed class SupplierInvoiceDisputedConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<SupplierInvoiceDisputedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<SupplierInvoiceDisputedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        await using var session = await PayableConsumerSession.OpenAsync(
            scopeFactory, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var evt = envelope.Payload;
        var existing = await session.Payables.FindBySourceAsync(
            envelope.TenantId, evt.SupplierInvoiceId, "supplier_invoice", cancellationToken)
            .ConfigureAwait(false);
        if (existing is null)
        {
            return;
        }

        if (existing.Status == PayableStatuses.Disputed)
        {
            return;
        }

        var actorId = envelope.ActorId is { } envelopeActor && envelopeActor != Guid.Empty
            ? envelopeActor
            : SupplierInvoiceMatchedConsumer.SystemActorId;
        if (existing.MarkDisputed(evt.Reason, actorId, clock))
        {
            await session.Dirty.MarkDirtyAsync(
                envelope.TenantId, existing.ProjectId, ForecastDirtyReasons.PayableDisputed,
                clock.UtcNow, cancellationToken).ConfigureAwait(false);
            await session.Payables.UpdateAsync(existing, cancellationToken).ConfigureAwait(false);
        }
    }
}
