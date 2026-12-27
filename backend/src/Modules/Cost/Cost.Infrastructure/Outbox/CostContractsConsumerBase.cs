using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cost.Infrastructure.Outbox;

/// <summary>
/// Shared transaction/RLS plumbing for Cost's Contracts event consumers (CST-208b). The consumer runs
/// inside the outbox delivery transaction, sets <c>app.tenant_id</c> for forced RLS, and enlists the
/// scoped <see cref="CostDbContext"/> on that same transaction so business rows and
/// <c>platform.processed_events</c> commit or roll back together.
/// </summary>
internal abstract class CostContractsConsumerBase<TEvent>(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory) : IdempotentConsumer<TEvent>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cost";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<TEvent> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        if (context.DbConnection is null || context.DbTransaction is null)
        {
            throw new InvalidOperationException($"Consumer '{ConsumerName}' requires an ADO.NET transaction.");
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

        await HandleContractsEventAsync(envelope, db, scope.ServiceProvider, cancellationToken)
            .ConfigureAwait(false);
    }

    protected abstract Task HandleContractsEventAsync(
        EventEnvelope<TEvent> envelope,
        CostDbContext db,
        IServiceProvider services,
        CancellationToken cancellationToken);
}
