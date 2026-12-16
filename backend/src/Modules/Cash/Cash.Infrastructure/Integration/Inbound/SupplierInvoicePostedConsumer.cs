using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// CSH-201: Consumes <c>procurement.supplier_invoice.posted.v1</c> and creates/updates the
/// <see cref="Payable"/> using the real <c>DueDate</c> carried by the posted event
/// (Spec 10 §6.3 BR-CSH-18). The payable write and processed-event marker share one transaction.
/// </summary>
public sealed class SupplierInvoicePostedConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<SupplierInvoicePostedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<SupplierInvoicePostedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        await using var session = await PayableConsumerSession.OpenAsync(
            scopeFactory, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var evt = envelope.Payload;
        var actorId = envelope.ActorId is { } envelopeActor && envelopeActor != Guid.Empty
            ? envelopeActor
            : SupplierInvoiceMatchedConsumer.SystemActorId;

        var existing = await session.Payables.FindBySourceAsync(
            envelope.TenantId, evt.SupplierInvoiceId, "supplier_invoice", cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            existing.ApplyPosted(
                evt.DueDate, evt.TotalAmount, evt.Currency, $"Invoice {evt.InvoiceNumber}",
                actorId, clock);
            await session.Dirty.MarkDirtyAsync(
                envelope.TenantId, existing.ProjectId, ForecastDirtyReasons.PayablePosted,
                clock.UtcNow, cancellationToken).ConfigureAwait(false);
            await session.Payables.UpdateAsync(existing, cancellationToken).ConfigureAwait(false);
            return;
        }

        var payable = Payable.Create(
            tenantId: envelope.TenantId,
            projectId: evt.ProjectId,
            sourceType: "supplier_invoice",
            sourceId: evt.SupplierInvoiceId,
            sourceVersion: 1,
            dueDate: evt.DueDate,
            amountBase: evt.TotalAmount,
            currency: evt.Currency,
            createdBy: actorId,
            clock: clock,
            notes: $"Invoice {evt.InvoiceNumber}");

        await session.Dirty.MarkDirtyAsync(
            envelope.TenantId, payable.ProjectId, ForecastDirtyReasons.PayablePosted,
            clock.UtcNow, cancellationToken).ConfigureAwait(false);
        await session.AddPayableWithSavepointAsync(context, payable, cancellationToken).ConfigureAwait(false);
    }
}
