using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Platform.Contracts;
using Construction.Cost.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cost.Infrastructure.Outbox;

/// <summary>
/// Reacts to approval outcomes for <c>cost.budget</c> records: an approved budget becomes the current
/// version (and supersedes the previous one), a rejected one is terminal. Idempotent via
/// <see cref="IdempotentConsumer{TEvent}"/> and the <c>platform.processed_events</c> table, so duplicate
/// or late delivery never produces a second state change.
/// </summary>
internal sealed class ApprovalOutcomeConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory,
    IClock clock) : IdempotentConsumer<ApprovalOutcomeEvent>(eventStore, tenantSetter)
    IServiceScopeFactory scopeFactory) : IdempotentConsumer<ApprovalOutcomeEvent>(eventStore, tenantSetter)
{
    public override string ConsumerName => "cost.budget_approval_outcome";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<ApprovalOutcomeEvent> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var approval = envelope.Payload;

        if (!string.Equals(approval.RecordType, ICostBudgetPlatformGateway.RecordType, StringComparison.Ordinal))
        {
            return;
        }

        if (context.DbConnection is null || context.DbTransaction is null)
        {
            throw new InvalidOperationException("The Cost approval consumer requires an ADO.NET transaction.");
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

        // A fresh scope has no ambient tenant, so the EF tenant filter (and the RLS session) would
        // hide the budget. The envelope's tenant is authoritative (validated by the base class).
        scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .SetTenant(new TenantId(envelope.TenantId));

        var db = scope.ServiceProvider.GetRequiredService<CostDbContext>();
        db.Database.SetDbConnection(context.DbConnection, contextOwnsConnection: false);
        await db.Database.UseTransactionAsync(context.DbTransaction, cancellationToken).ConfigureAwait(false);

        var publisher = new BudgetEventPublisher(
            db, scope.ServiceProvider.GetRequiredService<ITenantContext>(), clock);

        var budget = await db.Budgets
            .Include(b => b.Lines)
            .SingleOrDefaultAsync(b => b.Id == approval.RecordId, cancellationToken)
            .ConfigureAwait(false);

        if (budget is null)
        {
            throw new InvalidOperationException(
                $"Approval '{approval.Id}' refers to missing budget '{approval.RecordId}'.");
        }

        // Idempotency guard independent of the processed_events table: if the outcome was already
        // applied (or the budget never reached submitted with this approval), do nothing.
        if (budget.Status != BudgetStatus.Submitted || budget.ApprovalInstanceId != approval.Id)
        {
            return;
        }

        if (string.Equals(approval.Status, "approved", StringComparison.Ordinal))
        {
            budget.MarkApproved(approval.Id, clock.UtcNow);
            budget.MarkApproved(approval.Id, DateTimeOffset.UtcNow);

            var previous = await db.Budgets
                .FirstOrDefaultAsync(
                    b => b.ProjectId == budget.ProjectId
                         && b.IsCurrent
                         && b.Id != budget.Id,
                    cancellationToken).ConfigureAwait(false);

            if (previous is not null)
            {
                previous.MarkSuperseded();
            }

            // CST-206: the integration event is staged in this same Cost transaction, so the approval
            // and its publication commit together (T-206e-I01) and a rollback publishes nothing.
            publisher.PublishApproved(budget, causationId: approval.Id);

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        else if (string.Equals(approval.Status, "rejected", StringComparison.Ordinal))
        {
            budget.MarkRejected(approval.Comment, clock.UtcNow);
            budget.MarkRejected(approval.Comment, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
