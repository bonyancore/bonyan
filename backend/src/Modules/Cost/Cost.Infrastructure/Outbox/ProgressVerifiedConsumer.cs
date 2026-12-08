using Construction.Cost.Core.Domain.EarnedValue;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Planning.Contracts.Events;
using Construction.Cost.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cost.Infrastructure.Outbox;

/// <summary>
/// Projects only the real, transactionally published Planning verified-progress event into Cost.
/// Reported/unverified progress never enters this table.
/// </summary>
internal sealed class ProgressVerifiedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : IdempotentConsumer<ProgressVerifiedV1>(eventStore, tenantSetter)
{
    public override string ConsumerName => "cost.earned_value.progress_verified";
    public override string ModuleCode => "cost";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<ProgressVerifiedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        if (envelope.ProjectId is not { } projectId || projectId == Guid.Empty)
        {
            throw new InvalidOperationException(
                $"Planning progress event '{envelope.EventId}' has no project id.");
        }

        if (context.DbConnection is null || context.DbTransaction is null)
        {
            throw new InvalidOperationException("The Cost progress consumer requires an ADO.NET transaction.");
        }

        await using (var setTenant = context.DbConnection.CreateCommand())
        {
            setTenant.Transaction = context.DbTransaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            var tenantParameter = setTenant.CreateParameter();
            tenantParameter.ParameterName = "tenantId";
            tenantParameter.Value = envelope.TenantId.ToString();
            setTenant.Parameters.Add(tenantParameter);
            await setTenant.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        using var scope = scopeFactory.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .SetTenant(new TenantId(envelope.TenantId));

        var db = scope.ServiceProvider.GetRequiredService<CostDbContext>();
        db.Database.SetDbConnection(context.DbConnection, contextOwnsConnection: false);
        await db.Database.UseTransactionAsync(context.DbTransaction, cancellationToken).ConfigureAwait(false);

        var progress = envelope.Payload;
        db.VerifiedProgressPoints.Add(VerifiedProgressPoint.Create(
            Ids.New(),
            new TenantId(envelope.TenantId),
            projectId,
            progress.WorkPackageId,
            progress.ActivityId,
            progress.ProgressRecordId,
            progress.Version,
            progress.AsOfDate,
            progress.WpPctVerified,
            envelope.EventId,
            progress.SupersedesProgressRecordId,
            envelope.OccurredAt));

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

