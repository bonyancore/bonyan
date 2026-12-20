using System.Data.Common;
using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Events;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Core.Domain.Calculation;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Construction.Contracts.Infrastructure.Consumers;

/// <summary>
/// Consumes <c>platform.approval.approved.v1</c> and <c>platform.approval.rejected.v1</c>
/// for <c>contracts.payment_application</c> (Spec 09 §5.3, PLT-208).
/// </summary>
public sealed class ContractsApprovalOutcomeConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    TimeProvider timeProvider,
    ILogger<ContractsApprovalOutcomeConsumer> logger) : IdempotentConsumer<ApprovalOutcomeEvent>(eventStore, tenantSetter)
{
    public override string ModuleCode => "contracts";

    public override string ConsumerName => "contracts.payment_application_approval_outcome";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<ApprovalOutcomeEvent> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var payload = envelope.Payload;
        if (string.Equals(
                payload.RecordType,
                ContractsApprovalRecordTypes.RetentionRelease,
                StringComparison.OrdinalIgnoreCase))
        {
            await HandleRetentionReleaseOutcomeAsync(envelope, context, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!string.Equals(
                payload.RecordType,
                ContractsApprovalRecordTypes.PaymentApplication,
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (envelope.ActorId is not { } actorId || actorId == Guid.Empty)
        {
            logger.LogError(
                "Rejecting malformed approval outcome event {EventId} for application {ApplicationId}: missing or empty ActorId.",
                envelope.EventId,
                payload.RecordId);
            throw new InvalidOperationException(
                $"Approval outcome event '{envelope.EventId}' for payment application '{payload.RecordId}' has a missing or empty ActorId.");
        }

        if (context.DbConnection is not DbConnection dbConnection || context.DbTransaction is not DbTransaction dbTransaction)
        {
            throw new InvalidOperationException("ContractsApprovalOutcomeConsumer requires an active ADO.NET transaction.");
        }

        var tenantId = new TenantId(envelope.TenantId);

        await using (var setTenant = dbConnection.CreateCommand())
        {
            setTenant.Transaction = dbTransaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            var p = setTenant.CreateParameter();
            p.ParameterName = "tenantId";
            p.Value = tenantId.Value.ToString();
            setTenant.Parameters.Add(p);
            await setTenant.ExecuteNonQueryAsync(cancellationToken);
        }

        var options = new DbContextOptionsBuilder<ContractsDbContext>()
            .UseNpgsql(dbConnection)
            .Options;

        await using var db = new ContractsDbContext(options, new ConsumerTenantContext(tenantId));
        await db.Database.UseTransactionAsync(dbTransaction, cancellationToken);

        var app = await db.PaymentApplications
            .FirstOrDefaultAsync(
                a => a.TenantId == tenantId && a.Id == payload.RecordId,
                cancellationToken);

        if (app is null)
        {
            logger.LogWarning(
                "Approval outcome {Status} for unknown payment application {ApplicationId}.",
                payload.Status,
                payload.RecordId);
            return;
        }

        var now = envelope.OccurredAt == default ? timeProvider.GetUtcNow() : envelope.OccurredAt;

        if (string.Equals(payload.Status, "approved", StringComparison.OrdinalIgnoreCase))
        {
            var res = app.ApproveReview(actorId, now);
            if (res.IsFailure)
            {
                logger.LogWarning(
                    "Could not apply approval outcome to application {ApplicationId}: {Code} - {Message}",
                    app.Id,
                    res.Error.Code,
                    res.Error.Message);
                return;
            }

            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        if (string.Equals(payload.Status, "rejected", StringComparison.OrdinalIgnoreCase))
        {
            var res = app.RejectReview(actorId, payload.Comment, now);
            if (res.IsFailure)
            {
                logger.LogWarning(
                    "Could not apply rejection outcome to application {ApplicationId}: {Code} - {Message}",
                    app.Id,
                    res.Error.Code,
                    res.Error.Message);
                return;
            }

            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task HandleRetentionReleaseOutcomeAsync(
        EventEnvelope<ApprovalOutcomeEvent> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var payload = envelope.Payload;
        if (envelope.ActorId is not { } actorId || actorId == Guid.Empty)
        {
            logger.LogError(
                "Rejecting malformed approval outcome event {EventId} for retention release {ReleaseId}: missing or empty ActorId.",
                envelope.EventId,
                payload.RecordId);
            throw new InvalidOperationException(
                $"Approval outcome event '{envelope.EventId}' for retention release '{payload.RecordId}' has a missing or empty ActorId.");
        }

        if (context.DbConnection is not DbConnection dbConnection || context.DbTransaction is not DbTransaction dbTransaction)
        {
            throw new InvalidOperationException("ContractsApprovalOutcomeConsumer requires an active ADO.NET transaction.");
        }

        var tenantId = new TenantId(envelope.TenantId);

        await using (var setTenant = dbConnection.CreateCommand())
        {
            setTenant.Transaction = dbTransaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            var p = setTenant.CreateParameter();
            p.ParameterName = "tenantId";
            p.Value = tenantId.Value.ToString();
            setTenant.Parameters.Add(p);
            await setTenant.ExecuteNonQueryAsync(cancellationToken);
        }

        var options = new DbContextOptionsBuilder<ContractsDbContext>()
            .UseNpgsql(dbConnection)
            .Options;

        var tenantCtx = new ConsumerTenantContext(tenantId);
        await using var db = new ContractsDbContext(options, tenantCtx);
        await db.Database.UseTransactionAsync(dbTransaction, cancellationToken);

        var release = await db.RetentionReleases
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == payload.RecordId, cancellationToken);

        if (release is null)
        {
            logger.LogWarning(
                "Approval outcome {Status} for unknown retention release {ReleaseId}.",
                payload.Status,
                payload.RecordId);
            return;
        }

        var now = envelope.OccurredAt == default ? timeProvider.GetUtcNow() : envelope.OccurredAt;

        if (string.Equals(payload.Status, "approved", StringComparison.OrdinalIgnoreCase))
        {
            var ledgerEntries = await db.RetentionLedgerEntries
                .AsNoTracking()
                .Where(e => e.TenantId == tenantId && e.ContractId == release.ContractId)
                .ToListAsync(cancellationToken);

            var totals = RetentionCalculator.ComputeLedgerTotals(ledgerEntries);
            var res = release.Approve(null, payload.Comment, totals.CurrentBalance, actorId, now);
            if (res.IsFailure)
            {
                logger.LogWarning(
                    "Could not apply approval outcome to retention release {ReleaseId}: {Code} - {Message}",
                    release.Id,
                    res.Error.Code,
                    res.Error.Message);
                return;
            }

            var releasedEntryRes = RetentionLedgerEntry.CreateReleased(
                tenantId,
                release.ContractId,
                release.Id,
                release.ApprovedAmount!.Value,
                totals.CurrentBalance,
                DateOnly.FromDateTime(now.UtcDateTime),
                actorId,
                now);

            if (releasedEntryRes.IsFailure)
            {
                logger.LogWarning(
                    "Could not create released ledger entry for retention release {ReleaseId}: {Code} - {Message}",
                    release.Id,
                    releasedEntryRes.Error.Code,
                    releasedEntryRes.Error.Message);
                return;
            }

            var currency = await db.Contracts
                .AsNoTracking()
                .Where(c => c.Id == release.ContractId)
                .Select(c => c.Currency)
                .FirstOrDefaultAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(currency))
            {
                logger.LogWarning(
                    "Could not resolve contract currency for retention release {ReleaseId}; release event was not published.",
                    release.Id);
                return;
            }

            db.RetentionLedgerEntries.Add(releasedEntryRes.Value);
            var outbox = new EfOutboxWriter(db, tenantCtx);
            outbox.Publish(
                new RetentionReleasedV1(
                    release.Id,
                    release.ContractId,
                    release.ProjectId,
                    release.Stage.ToDbString(),
                    release.ApprovedAmount.Value,
                    release.ExpectedReceiptDate,
                    release.Status.ToDbString(),
                    currency),
                projectId: release.ProjectId,
                actorId: actorId);

            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        if (string.Equals(payload.Status, "rejected", StringComparison.OrdinalIgnoreCase))
        {
            var res = release.Reject(payload.Comment ?? "Rejected in approval workflow.", actorId, now);
            if (res.IsSuccess)
            {
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        else if (string.Equals(payload.Status, "cancelled", StringComparison.OrdinalIgnoreCase))
        {
            var res = release.Cancel(payload.Comment ?? "Cancelled in approval workflow.", actorId, now);
            if (res.IsSuccess)
            {
                await db.SaveChangesAsync(cancellationToken);
            }
        }
    }
}

internal sealed class ConsumerTenantContext(TenantId tenantId) : ITenantContext
{
    public TenantId Current => tenantId;
    public bool HasTenant => true;
}
