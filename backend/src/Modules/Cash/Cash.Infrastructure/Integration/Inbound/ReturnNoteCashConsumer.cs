using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// Consumes <c>procurement.return_note.posted.v1</c>. A supplier return creates a receivable from
/// the supplier for the returned value, so the cash balance improves by the return amount (PRC-409).
/// </summary>
public sealed class ReturnNotePostedCashConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<ReturnNotePostedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    public override string ConsumerName => "cash.procurement_return_note_posted";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<ReturnNotePostedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var evt = envelope.Payload;
        if (evt.TotalAmount <= 0m)
            return;

        await using var session = await PayableConsumerSession.OpenAsync(
            scopeFactory, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var existing = await session.Receivables.FindBySourceAsync(
            envelope.TenantId, evt.ReturnNoteId, "supplier_return", cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return;

        var actorId = envelope.ActorId is { } envelopeActor && envelopeActor != Guid.Empty
            ? envelopeActor
            : SupplierInvoiceMatchedConsumer.SystemActorId;
        var receivable = Receivable.Create(
            tenantId: envelope.TenantId,
            projectId: evt.ProjectId,
            sourceType: "supplier_return",
            sourceId: evt.ReturnNoteId,
            sourceVersion: 1,
            expectedDate: evt.ReturnDate,
            amountBase: evt.TotalAmount,
            currency: evt.Currency,
            probabilityPct: 100,
            createdBy: actorId,
            clock: clock,
            notes: $"Return {evt.ReturnNumber}: {evt.Reason}");

        await session.Dirty.MarkDirtyAsync(
            envelope.TenantId, evt.ProjectId, ForecastDirtyReasons.ReceivableCreated,
            clock.UtcNow, cancellationToken).ConfigureAwait(false);
        await session.Receivables.AddAsync(receivable, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Consumes <c>procurement.return_note.cancelled.v1</c> and removes the supplier-return receivable,
/// so a cancelled return no longer improves the cash balance (PRC-409).
/// </summary>
public sealed class ReturnNoteCancelledCashConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<ReturnNoteCancelledV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    public override string ConsumerName => "cash.procurement_return_note_cancelled";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<ReturnNoteCancelledV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        await using var session = await PayableConsumerSession.OpenAsync(
            scopeFactory, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var existing = await session.Receivables.FindBySourceAsync(
            envelope.TenantId, envelope.Payload.ReturnNoteId, "supplier_return", cancellationToken).ConfigureAwait(false);
        if (existing is null)
            return;

        await session.Dirty.MarkDirtyAsync(
            envelope.TenantId, envelope.Payload.ProjectId, ForecastDirtyReasons.PayableReversed,
            clock.UtcNow, cancellationToken).ConfigureAwait(false);
        await session.Receivables.RemoveAsync(existing, cancellationToken).ConfigureAwait(false);
    }
}
