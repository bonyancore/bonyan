using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Contracts.Contracts.Events;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// Consumes <c>contracts.variation.approved.v1</c> and creates a receivable for an approved
/// addition variation (<c>sourceType = variation_order</c>), so the collection trace links back to
/// the variation order and its contract (G16).
/// </summary>
public sealed class VariationApprovedCashConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<VariationOrderApprovedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    public override string ConsumerName => "cash.contracts_variation_approved";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<VariationOrderApprovedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var evt = envelope.Payload;
        if (evt.ApprovedAmount <= 0m || string.IsNullOrWhiteSpace(evt.Currency))
            return;

        await using var session = await PayableConsumerSession.OpenAsync(
            scopeFactory, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var existing = await session.Receivables.FindBySourceAsync(
            envelope.TenantId, evt.VariationOrderId, "variation_order", cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return;

        var actorId = envelope.ActorId is { } envelopeActor && envelopeActor != Guid.Empty
            ? envelopeActor
            : SupplierInvoiceMatchedConsumer.SystemActorId;
        var expectedDate = DateOnly.FromDateTime(evt.ApprovedAt.UtcDateTime);
        var receivable = Receivable.Create(
            tenantId: envelope.TenantId,
            projectId: evt.ProjectId,
            sourceType: "variation_order",
            sourceId: evt.VariationOrderId,
            sourceVersion: 1,
            expectedDate: expectedDate,
            amountBase: evt.ApprovedAmount,
            currency: evt.Currency,
            probabilityPct: 100,
            createdBy: actorId,
            clock: clock,
            notes: $"Variation {evt.VariationNumber}: {evt.ApprovedAmount}",
            sourceParentId: evt.ContractId);

        await session.Dirty.MarkDirtyAsync(
            envelope.TenantId, evt.ProjectId, ForecastDirtyReasons.ReceivableCreated,
            clock.UtcNow, cancellationToken).ConfigureAwait(false);
        await session.Receivables.AddAsync(receivable, cancellationToken).ConfigureAwait(false);
    }
}
