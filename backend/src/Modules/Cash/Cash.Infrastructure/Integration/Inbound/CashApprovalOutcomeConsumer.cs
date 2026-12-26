using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Integration.Inbound;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// CSH-207: consumes approved/rejected write-off outcomes. A pending write-off never changes
/// its receivable; only an approved event applies the write-off, in the consumer transaction.
/// </summary>
internal sealed class CashApprovalOutcomeConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    TimeProvider timeProvider,
    ILogger<CashApprovalOutcomeConsumer> logger)
    : IdempotentConsumer<ApprovalOutcomeEvent>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    public override string ConsumerName => "cash.receivable_write_off_approval_outcome";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<ApprovalOutcomeEvent> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var payload = envelope.Payload;
        if (!string.Equals(payload.RecordType, CashApprovalRecordTypes.WriteOff, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (envelope.ActorId is not { } actorId || actorId == Guid.Empty)
        {
            throw new InvalidOperationException(
                $"Approval outcome event '{envelope.EventId}' for write-off '{payload.RecordId}' has a missing or empty ActorId.");
        }

        await using var session = await PayableConsumerSession.OpenAsync(
            scopeFactory, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var writeOff = await session.Db.ReceivableWriteOffs
            .FirstOrDefaultAsync(
                x => x.TenantId == envelope.TenantId && x.Id == payload.RecordId,
                cancellationToken)
            .ConfigureAwait(false);
        if (writeOff is null)
        {
            logger.LogWarning(
                "Approval outcome {Status} for unknown Cash write-off {WriteOffId}.",
                payload.Status,
                payload.RecordId);
            return;
        }

        var now = envelope.OccurredAt == default ? timeProvider.GetUtcNow() : envelope.OccurredAt;
        var approved = string.Equals(payload.Status, "approved", StringComparison.OrdinalIgnoreCase);
        var rejected = string.Equals(payload.Status, "rejected", StringComparison.OrdinalIgnoreCase);
        if (!approved && !rejected)
        {
            return;
        }

        if (!writeOff.ApplyApprovalOutcome(approved, actorId, payload.Comment, now))
        {
            return;
        }

        if (approved)
        {
            var receivable = await session.Db.Receivables
                .FirstOrDefaultAsync(
                    x => x.TenantId == envelope.TenantId && x.Id == writeOff.ReceivableId,
                    cancellationToken)
                .ConfigureAwait(false);
            if (receivable is null)
            {
                logger.LogWarning(
                    "Approved write-off {WriteOffId} references unknown receivable {ReceivableId}.",
                    writeOff.Id,
                    writeOff.ReceivableId);
                return;
            }

            receivable.ApplyWriteOff(
                DateOnly.FromDateTime(now.UtcDateTime),
                writeOff.AmountBase,
                writeOff.Reason,
                actorId,
                now);
            writeOff.MarkExecuted(actorId, now);
        }

        await session.Db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
