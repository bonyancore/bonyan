using Construction.Messaging;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Procurement.Infrastructure.Outbox;

internal static class ProcurementConsumerDbContext
{
    public static async Task AttachToTransactionAsync(
        ProcurementDbContext db,
        IConsumerTransactionContext context,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var connection = context.DbConnection
            ?? throw new InvalidOperationException("The Procurement event consumer requires an ADO.NET connection.");
        var transaction = context.DbTransaction
            ?? throw new InvalidOperationException("The Procurement event consumer requires an ADO.NET transaction.");

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.Transaction = transaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            var tenantParameter = setTenant.CreateParameter();
            tenantParameter.ParameterName = "tenantId";
            tenantParameter.Value = tenantId.ToString();
            setTenant.Parameters.Add(tenantParameter);
            await setTenant.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        db.Database.SetDbConnection(connection, contextOwnsConnection: false);
        await db.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);
    }
}
