using System.Data.Common;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Planning.Contracts.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Construction.Contracts.Infrastructure.Consumers;

/// <summary>
/// Consumes <c>planning.progress.verified.v1</c> and appends verified progress facts
/// to <c>contracts.executed_quantity_facts</c> (Spec 09 §4.11, §8.2).
/// </summary>
public sealed class ProgressFeedHandler(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    ILogger<ProgressFeedHandler> logger) : IdempotentConsumer<ProgressVerifiedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "contracts";

    public override string ConsumerName => "contracts.progress_verified_feed";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<ProgressVerifiedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var payload = envelope.Payload;
        if (envelope.ProjectId is not { } projectId || projectId == Guid.Empty)
        {
            logger.LogWarning(
                "Skipping planning.progress.verified.v1 event {EventId} without ProjectId.",
                envelope.EventId);
            return;
        }

        if (payload.VerifiedQty is not { } verifiedQty)
        {
            return;
        }

        if (context.DbConnection is not DbConnection dbConnection || context.DbTransaction is not DbTransaction dbTransaction)
        {
            throw new InvalidOperationException("ProgressFeedHandler requires an active ADO.NET transaction.");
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

        var exists = await db.ExecutedQuantityFacts
            .AsNoTracking()
            .AnyAsync(
                f => f.TenantId == tenantId
                     && f.ProgressRecordId == payload.ProgressRecordId
                     && f.Version == payload.Version,
                cancellationToken);

        if (exists)
        {
            return;
        }

        var fact = ExecutedQuantityFact.CreateVerified(
            tenantId,
            projectId,
            payload.WorkPackageId,
            payload.ActivityId,
            payload.ProgressRecordId,
            payload.Version,
            verifiedQty,
            payload.UnitCode ?? "unit",
            payload.ActivityPctVerified,
            payload.VerifiedBy,
            envelope.OccurredAt,
            payload.EntryDate,
            envelope.EventId);

        db.ExecutedQuantityFacts.Add(fact);
        await db.SaveChangesAsync(cancellationToken);
    }
}
