using Construction.Cash.Contracts;
using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// CSH-201: Consumes <c>procurement.supplier_invoice.matched.v1</c> (PRC-410).
/// Creation/update with the real due date is owned by <see cref="SupplierInvoicePostedConsumer"/>;
/// this consumer handles reversal/cancellation removal and restores a disputed payable when the
/// invoice is matched again (Spec 10 §6.3 BR-CSH-21).
/// </summary>
public sealed class SupplierInvoiceMatchedConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<SupplierInvoiceMatchedV1>(eventStore, tenantSetter)
{
    /// <summary>Stable non-empty actor for system-event payable writes when the envelope has no actor.</summary>
    public static readonly Guid SystemActorId = Guid.Parse("00000000-0000-0000-0000-00000000c501");

    public override string ModuleCode => "cash";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<SupplierInvoiceMatchedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        await using var session = await PayableConsumerSession.OpenAsync(
            scopeFactory, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var evt = envelope.Payload;
        var existing = await session.Payables.FindBySourceAsync(
            envelope.TenantId, evt.SupplierInvoiceId, "supplier_invoice", cancellationToken)
            .ConfigureAwait(false);

        var isReversal = evt.Reversal
            || string.Equals(evt.Status, "rejected", StringComparison.OrdinalIgnoreCase)
            || string.Equals(evt.Status, "cancelled", StringComparison.OrdinalIgnoreCase);

        if (isReversal)
        {
            if (existing is not null)
            {
                await session.Dirty.MarkDirtyAsync(
                    envelope.TenantId, existing.ProjectId, ForecastDirtyReasons.PayableReversed,
                    clock.UtcNow, cancellationToken).ConfigureAwait(false);
                await session.Payables.RemoveAsync(existing, cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        if (existing is null || existing.Status != PayableStatuses.Disputed)
        {
            return;
        }

        var actorId = envelope.ActorId is { } envelopeActor && envelopeActor != Guid.Empty
            ? envelopeActor
            : SystemActorId;
        if (existing.RestoreFromDispute(actorId, clock))
        {
            await session.Dirty.MarkDirtyAsync(
                envelope.TenantId, existing.ProjectId, ForecastDirtyReasons.PayableRestored,
                clock.UtcNow, cancellationToken).ConfigureAwait(false);
            await session.Payables.UpdateAsync(existing, cancellationToken).ConfigureAwait(false);
        }
    }
}
