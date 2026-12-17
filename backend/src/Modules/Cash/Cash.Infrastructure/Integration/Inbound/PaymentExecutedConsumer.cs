using Construction.Cash.Contracts;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// CSH-201: Consumes <c>procurement.payment.executed.v1</c> (PRC-411), updates each allocated
/// supplier-invoice <see cref="Core.Domain.Payable"/> using <see cref="PaymentExecutedAllocationV1.CashAmount"/>,
/// handles partial payments and reversals, and marks affected project forecasts dirty.
/// </summary>
public sealed class PaymentExecutedConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<PaymentExecutedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<PaymentExecutedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        await using var session = await PayableConsumerSession.OpenAsync(
            scopeFactory, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var evt = envelope.Payload;
        var actorId = envelope.ActorId is { } envelopeActor && envelopeActor != Guid.Empty
            ? envelopeActor
            : SupplierInvoiceMatchedConsumer.SystemActorId;

        var dirtyReason = evt.Reversal ? ForecastDirtyReasons.PayableReversed : ForecastDirtyReasons.PayablePaid;
        var updatedPayables = new List<Core.Domain.Payable>();

        foreach (var allocation in evt.Allocations)
        {
            if (allocation.CashAmount <= 0m)
            {
                continue;
            }

            var payable = await session.Payables.FindBySourceAsync(
                envelope.TenantId, allocation.InvoiceId, "supplier_invoice", cancellationToken)
                .ConfigureAwait(false)
                ?? throw new InvalidOperationException(
                    $"Payable for supplier invoice {allocation.InvoiceId} does not exist yet for payment {evt.PaymentNumber}.");

            if (evt.Reversal)
            {
                payable.ReversePayment(allocation.CashAmount, actorId, clock);
            }
            else
            {
                payable.RecordPayment(allocation.CashAmount, evt.ExecutedDate, actorId, clock);
            }

            await session.Dirty.MarkDirtyAsync(
                envelope.TenantId, payable.ProjectId, dirtyReason, clock.UtcNow, cancellationToken)
                .ConfigureAwait(false);
            updatedPayables.Add(payable);
        }

        foreach (var payable in updatedPayables)
        {
            await session.Payables.UpdateAsync(payable, cancellationToken).ConfigureAwait(false);
        }
    }
}
