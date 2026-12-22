using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Contracts.Contracts.Events;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// Consumes <c>contracts.retention.released.v1</c> and creates a receivable for the approved
/// retention release (sourceType <c>retention_release</c>) (G15).
/// </summary>
public sealed class RetentionReleasedCashConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<RetentionReleasedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    public override string ConsumerName => "cash.contracts_retention_released";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<RetentionReleasedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var evt = envelope.Payload;
        if (evt.ApprovedAmount <= 0m || string.IsNullOrWhiteSpace(evt.Currency))
            return;

        await using var session = await PayableConsumerSession.OpenAsync(
            scopeFactory, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var existing = await session.Receivables.FindBySourceAsync(
            envelope.TenantId, evt.ReleaseId, "retention_release", cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return;

        var actorId = SupplierInvoiceMatchedConsumer.SystemActorId;
        var expectedDate = evt.ExpectedReceiptDate ?? DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var receivable = Receivable.Create(
            tenantId: envelope.TenantId,
            projectId: evt.ProjectId,
            sourceType: "retention_release",
            sourceId: evt.ReleaseId,
            sourceVersion: 1,
            expectedDate: expectedDate,
            amountBase: evt.ApprovedAmount,
            currency: evt.Currency,
            probabilityPct: 100,
            createdBy: actorId,
            clock: clock,
            notes: $"Retention release {evt.ReleaseId} ({evt.Stage}): {evt.ApprovedAmount}",
            sourceParentId: evt.ContractId);

        await session.Dirty.MarkDirtyAsync(
            envelope.TenantId, evt.ProjectId, ForecastDirtyReasons.ReceivableCreated,
            clock.UtcNow, cancellationToken).ConfigureAwait(false);
        await session.Receivables.AddAsync(receivable, cancellationToken).ConfigureAwait(false);
    }
}
