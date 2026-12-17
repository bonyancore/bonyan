using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cost.Infrastructure.Outbox;

/// <summary>
/// Shared transaction/RLS plumbing for Cost outbox consumers so each consumer only maps its event
/// into <see cref="ILedgerWriter"/> calls inside the outbox delivery transaction.
/// </summary>
internal abstract class CostLedgerConsumerBase<TEvent>(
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
            var param = setTenant.CreateParameter();
            param.ParameterName = "tenantId";
            param.Value = envelope.TenantId.ToString();
            setTenant.Parameters.Add(param);
            await setTenant.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        using var scope = scopeFactory.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .SetTenant(new TenantId(envelope.TenantId));

        var db = scope.ServiceProvider.GetRequiredService<CostDbContext>();
        db.Database.SetDbConnection(context.DbConnection, contextOwnsConnection: false);
        await db.Database.UseTransactionAsync(context.DbTransaction, cancellationToken).ConfigureAwait(false);

        var writer = scope.ServiceProvider.GetRequiredService<ILedgerWriter>();
        await HandleLedgerAsync(envelope, db, writer, cancellationToken).ConfigureAwait(false);
    }

    protected abstract Task HandleLedgerAsync(
        EventEnvelope<TEvent> envelope,
        CostDbContext db,
        ILedgerWriter writer,
        CancellationToken cancellationToken);

    protected static async Task<(Guid ProjectId, string Currency, decimal FxRate, Guid? WorkPackageId, Guid? CostCodeId)?> FindSourceDefaultsAsync(
        CostDbContext db,
        string sourceType,
        Guid sourceId,
        CancellationToken cancellationToken)
    {
        var entry = await db.Entries
            .AsNoTracking()
            .Where(e => e.SourceType == sourceType && e.SourceId == sourceId)
            .Select(e => new { e.ProjectId, e.Currency, e.FxRate, e.WorkPackageId, e.CostCodeId })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return entry is null ? null : (entry.ProjectId, entry.Currency, entry.FxRate, entry.WorkPackageId, entry.CostCodeId);
    }
}
