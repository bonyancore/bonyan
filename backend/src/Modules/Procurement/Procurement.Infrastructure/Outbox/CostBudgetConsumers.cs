using Construction.Cost.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.ReadModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Procurement.Infrastructure.Outbox;

internal abstract class CostBudgetConsumerBase<TEvent>(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : IdempotentConsumer<TEvent>(eventStore, tenantSetter)
    where TEvent : class, IIntegrationEvent
{
    public override string ModuleCode => "procurement";

    protected async Task ApplyAsync(
        EventEnvelope<TEvent> envelope,
        IConsumerTransactionContext context,
        Guid budgetId,
        Guid projectId,
        int version,
        string currency,
        IReadOnlyList<BudgetLineV1> lines,
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ProcurementDbContext>();
        await ProcurementConsumerDbContext.AttachToTransactionAsync(
            db, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var existing = await db.BudgetLines
            .Where(item => item.ProjectId == projectId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (existing.Any(item => item.BudgetId == budgetId && item.BudgetVersion >= version) ||
            existing.Any(item => item.UpdatedAt > envelope.OccurredAt))
            return;

        var grouped = lines.GroupBy(line => (line.WorkPackageId, line.CostCodeId)).ToArray();
        if (grouped.Any(group => group.Count() != 1))
            throw new InvalidOperationException("An approved Cost budget contains duplicate work-package and cost-code lines.");

        db.BudgetLines.RemoveRange(existing);
        db.BudgetLines.AddRange(grouped.Select(group => ProcurementBudgetLineReadModel.FromEvent(
            new TenantId(envelope.TenantId), budgetId, projectId, version, currency, envelope.OccurredAt, group.Single())));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class BudgetApprovedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : CostBudgetConsumerBase<BudgetApprovedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "procurement.cost_budget_approved";

    protected override Task HandleInTransactionAsync(
        EventEnvelope<BudgetApprovedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken) => ApplyAsync(
        envelope, context,
        envelope.Payload.BudgetId,
        envelope.Payload.ProjectId,
        envelope.Payload.Version,
        envelope.Payload.Currency,
        envelope.Payload.Lines,
        cancellationToken);
}

internal sealed class BudgetRevisedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : CostBudgetConsumerBase<BudgetRevisedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "procurement.cost_budget_revised";

    protected override Task HandleInTransactionAsync(
        EventEnvelope<BudgetRevisedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken) => ApplyAsync(
        envelope, context,
        envelope.Payload.BudgetId,
        envelope.Payload.ProjectId,
        envelope.Payload.Version,
        envelope.Payload.Currency,
        envelope.Payload.Lines,
        cancellationToken);
}
