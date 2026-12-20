using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// PRC-411 / CSH-201: consumes <c>procurement.payment.scheduled.v1</c> and moves each allocated
/// invoice payable to scheduled with the bank schedule date as its planned pay date.
/// </summary>
public sealed class PaymentScheduledConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<PaymentScheduledV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    public override string ConsumerName => "cash.procurement_payment_scheduled";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<PaymentScheduledV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        await using var session = await PayableConsumerSession.OpenAsync(
            scopeFactory, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var evt = envelope.Payload;
        var actorId = envelope.ActorId is { } envelopeActor && envelopeActor != Guid.Empty
            ? envelopeActor
            : SupplierInvoiceMatchedConsumer.SystemActorId;

        foreach (var allocation in evt.Allocations)
        {
            var payable = await session.Payables.FindBySourceAsync(
                envelope.TenantId, allocation.InvoiceId, "supplier_invoice", cancellationToken)
                .ConfigureAwait(false);
            if (payable is null)
            {
                continue;
            }

            if (payable.ApplyPaymentScheduled(evt.ScheduledDate, actorId, clock))
            {
                await session.Dirty.MarkDirtyAsync(
                    envelope.TenantId, payable.ProjectId, ForecastDirtyReasons.PayablePosted,
                    clock.UtcNow, cancellationToken).ConfigureAwait(false);
                await session.Payables.UpdateAsync(payable, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}

/// <summary>
/// PRC-411 / CSH-201: consumes <c>procurement.payment.executed.v1</c>. A normal event marks the
/// allocated invoice payable as paid; a reversal (negative cash amount, Reversal = true) reopens it.
/// </summary>
public sealed class PaymentExecutedConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<PaymentExecutedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    public override string ConsumerName => "cash.procurement_payment_executed";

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

        foreach (var allocation in evt.Allocations)
        {
            var payable = await session.Payables.FindBySourceAsync(
                envelope.TenantId, allocation.InvoiceId, "supplier_invoice", cancellationToken)
                .ConfigureAwait(false);
            if (payable is null)
            {
                continue;
            }

            var changed = evt.Reversal || allocation.CashAmount < 0m
                ? payable.ReversePaymentExecution(actorId, clock)
                : payable.ApplyPaymentExecuted(evt.ExecutedDate, allocation.CashAmount == 0m ? evt.Amount : allocation.CashAmount, actorId, clock);
            if (changed)
            {
                await session.Dirty.MarkDirtyAsync(
                    envelope.TenantId, payable.ProjectId,
                    evt.Reversal ? ForecastDirtyReasons.PayableReversed : ForecastDirtyReasons.PayablePosted,
                    clock.UtcNow, cancellationToken).ConfigureAwait(false);
                await session.Payables.UpdateAsync(payable, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
