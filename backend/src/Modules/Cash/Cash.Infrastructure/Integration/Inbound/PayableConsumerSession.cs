using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// Shared transaction-scoped session for inbound Cash consumers. Writes stay on the
/// <see cref="IConsumerTransactionContext"/> transaction so business rows and
/// <c>platform.processed_events</c> commit or roll back together.
/// </summary>
internal sealed class PayableConsumerSession : IAsyncDisposable
{
    private readonly AsyncServiceScope _scope;
    private readonly IDisposable _tenantScope;

    private PayableConsumerSession(
        AsyncServiceScope scope,
        IDisposable tenantScope,
        CashDbContext db,
        IPayableRepository payables,
        IReceivableRepository receivables,
        IForecastDirtyTracker dirty)
    {
        _scope = scope;
        _tenantScope = tenantScope;
        Db = db;
        Payables = payables;
        Receivables = receivables;
        Dirty = dirty;
    }

    public CashDbContext Db { get; }
    public IPayableRepository Payables { get; }
    public IReceivableRepository Receivables { get; }
    public IForecastDirtyTracker Dirty { get; }

    public static async Task<PayableConsumerSession> OpenAsync(
        IServiceScopeFactory scopeFactory,
        IConsumerTransactionContext context,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        if (context.DbConnection is null || context.DbTransaction is null)
        {
            throw new InvalidOperationException(
                "Supplier invoice Cash consumers require an ADO.NET transaction context.");
        }

        await using (var setTenant = context.DbConnection.CreateCommand())
        {
            setTenant.Transaction = context.DbTransaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            var parameter = setTenant.CreateParameter();
            parameter.ParameterName = "tenantId";
            parameter.Value = tenantId.ToString();
            setTenant.Parameters.Add(parameter);
            await setTenant.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var scope = scopeFactory.CreateAsyncScope();
        var tenantScope = scope.ServiceProvider
            .GetRequiredService<ITenantSetter>()
            .BeginScope(new TenantId(tenantId));

        var db = scope.ServiceProvider.GetRequiredService<CashDbContext>();
        db.Database.SetDbConnection(context.DbConnection, contextOwnsConnection: false);
        await db.Database.UseTransactionAsync(context.DbTransaction, cancellationToken).ConfigureAwait(false);

        var payables = scope.ServiceProvider.GetRequiredService<IPayableRepository>();
        var receivables = scope.ServiceProvider.GetRequiredService<IReceivableRepository>();
        var dirty = scope.ServiceProvider.GetRequiredService<IForecastDirtyTracker>();
        return new PayableConsumerSession(scope, tenantScope, db, payables, receivables, dirty);
    }

    public async Task AddPayableWithSavepointAsync(
        IConsumerTransactionContext context,
        Payable payable,
        CancellationToken cancellationToken)
    {
        await using (var savepoint = context.DbConnection!.CreateCommand())
        {
            savepoint.Transaction = context.DbTransaction;
            savepoint.CommandText = "SAVEPOINT cash_payable_insert;";
            await savepoint.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            await Payables.AddAsync(payable, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            await using var rollback = context.DbConnection.CreateCommand();
            rollback.Transaction = context.DbTransaction;
            rollback.CommandText = "ROLLBACK TO SAVEPOINT cash_payable_insert;";
            await rollback.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
        || exception.GetBaseException() is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    public async ValueTask DisposeAsync()
    {
        _tenantScope.Dispose();
        await _scope.DisposeAsync().ConfigureAwait(false);
    }
}
