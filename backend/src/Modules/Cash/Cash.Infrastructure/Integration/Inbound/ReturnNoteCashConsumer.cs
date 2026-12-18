using Construction.Cash.Contracts;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// Consumes <c>procurement.return_note.posted.v1</c> and <c>cancelled.v1</c>. A supplier return does
/// not change a supplier invoice payable until a credit note is posted, so this consumer marks the
/// project forecast dirty to refresh the cash view after the return (PRC-409).
/// </summary>
public sealed class ReturnNotePostedCashConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<ReturnNotePostedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<ReturnNotePostedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        await using var session = await PayableConsumerSession.OpenAsync(
            scopeFactory, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);
        await session.Dirty.MarkDirtyAsync(
            envelope.TenantId, envelope.Payload.ProjectId, ForecastDirtyReasons.PayablePosted,
            clock.UtcNow, cancellationToken).ConfigureAwait(false);
    }
}

public sealed class ReturnNoteCancelledCashConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<ReturnNoteCancelledV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<ReturnNoteCancelledV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        await using var session = await PayableConsumerSession.OpenAsync(
            scopeFactory, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);
        await session.Dirty.MarkDirtyAsync(
            envelope.TenantId, envelope.Payload.ProjectId, ForecastDirtyReasons.PayablePosted,
            clock.UtcNow, cancellationToken).ConfigureAwait(false);
    }
}
