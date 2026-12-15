using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// CSH-201: Consumes <c>procurement.supplier_invoice.matched.v1</c> (PRC-410) and maintains the
/// <see cref="Payable"/> for the outflow side of the cash forecast.
/// Spec 10 §2 / F4: matched supplier invoices are payables; a matched reversal (cancel/reject)
/// removes the payable again.
///
/// Due date gap: <see cref="SupplierInvoiceMatchedV1"/> does not carry <c>DueDate</c>. The existing
/// R1 fallback (clock + 30 days) is kept until the owner approves a rule or Procurement (D4) adds
/// <c>DueDate</c> to the matched contract. See PR description.
///
/// All writes use the transaction supplied by <see cref="IConsumerTransactionContext"/>, so the
/// payable row and <c>platform.processed_events</c> commit or roll back together.
/// </summary>
public sealed class SupplierInvoiceMatchedConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<SupplierInvoiceMatchedV1>(eventStore, tenantSetter)
{
    /// <summary>Stable non-empty actor for system-event payable creation when the envelope has no actor.</summary>
    public static readonly Guid SystemActorId = Guid.Parse("00000000-0000-0000-0000-00000000c501");

    public override string ModuleCode => "cash";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<SupplierInvoiceMatchedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        if (context.DbConnection is null || context.DbTransaction is null)
        {
            throw new InvalidOperationException(
                "SupplierInvoiceMatchedConsumer requires an ADO.NET transaction context.");
        }

        var evt = envelope.Payload;

        await using (var setTenant = context.DbConnection.CreateCommand())
        {
            setTenant.Transaction = context.DbTransaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            var parameter = setTenant.CreateParameter();
            parameter.ParameterName = "tenantId";
            parameter.Value = envelope.TenantId.ToString();
            setTenant.Parameters.Add(parameter);
            await setTenant.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        using var scopedTenant = scope.ServiceProvider
            .GetRequiredService<ITenantSetter>()
            .BeginScope(new TenantId(envelope.TenantId));

        var db = scope.ServiceProvider.GetRequiredService<Persistence.CashDbContext>();
        db.Database.SetDbConnection(context.DbConnection, contextOwnsConnection: false);
        await db.Database.UseTransactionAsync(context.DbTransaction, cancellationToken).ConfigureAwait(false);

        var repository = scope.ServiceProvider.GetRequiredService<IPayableRepository>();

        var existing = await repository.FindBySourceAsync(
            envelope.TenantId, evt.SupplierInvoiceId, "supplier_invoice", cancellationToken)
            .ConfigureAwait(false);

        var isReversal = evt.Reversal
            || string.Equals(evt.Status, "rejected", StringComparison.OrdinalIgnoreCase)
            || string.Equals(evt.Status, "cancelled", StringComparison.OrdinalIgnoreCase);

        if (isReversal)
        {
            if (existing is not null)
            {
                await repository.RemoveAsync(existing, cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        if (existing is not null)
        {
            return;
        }

        // Existing R1 fallback; pending owner approval / D4 contract change (DueDate on MatchedV1).
        var dueDate = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime.AddDays(30));
        var actorId = envelope.ActorId is { } envelopeActor && envelopeActor != Guid.Empty
            ? envelopeActor
            : SystemActorId;

        var payable = Payable.Create(
            tenantId: envelope.TenantId,
            projectId: evt.ProjectId,
            sourceType: "supplier_invoice",
            sourceId: evt.SupplierInvoiceId,
            sourceVersion: 1,
            dueDate: dueDate,
            amountBase: evt.TotalAmount,
            currency: evt.Currency,
            createdBy: actorId,
            clock: clock,
            notes: $"Invoice {evt.InvoiceNumber}");

        // A concurrent delivery with a different EventId can still race on uq_payables_tenant_source.
        // Use a savepoint so the aborted INSERT does not poison the consumer transaction; the
        // unique constraint has already guaranteed the payable exists.
        await using (var savepoint = context.DbConnection.CreateCommand())
        {
            savepoint.Transaction = context.DbTransaction;
            savepoint.CommandText = "SAVEPOINT cash_payable_insert;";
            await savepoint.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            await repository.AddAsync(payable, cancellationToken).ConfigureAwait(false);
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
}
