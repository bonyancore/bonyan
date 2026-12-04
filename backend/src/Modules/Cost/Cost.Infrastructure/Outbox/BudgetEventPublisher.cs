using Construction.Cost.Contracts.Events;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Core.Integration.Outbound;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;

namespace Construction.Cost.Infrastructure.Outbox;

/// <summary>
/// Publishes the budget integration events for the domain events an aggregate raised. It writes
/// through the real <see cref="EfOutboxWriter"/> bound to <see cref="CostDbContext"/>, so the outbox
/// row is staged in the same change tracker and commits in the same transaction as the approval
/// (T-206e-I01). Cost cannot use the host's <c>IOutbox</c> registration: that one is bound to
/// Platform's context, and a row written there would commit on a different connection.
/// </summary>
internal sealed class BudgetEventPublisher
{
    private readonly EfOutboxWriter _outbox;

    public BudgetEventPublisher(CostDbContext db, ITenantContext tenantContext, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(tenantContext);
        ArgumentNullException.ThrowIfNull(clock);

        _outbox = new EfOutboxWriter(db, tenantContext, clock);
    }

    /// <summary>
    /// Publishes every publishable domain event of <paramref name="budget"/>, then clears them so a
    /// repeated save cannot publish the same approval twice.
    /// </summary>
    /// <param name="budget">The aggregate whose domain events are being translated.</param>
    /// <param name="causationId">
    /// The id of the event that caused this approval (the approval outcome event), so a consumer can
    /// trace the chain back to the decision.
    /// </param>
    /// <returns>The number of integration events staged in the outbox.</returns>
    public int PublishApproved(CostBudget budget, Guid? causationId)
    {
        ArgumentNullException.ThrowIfNull(budget);

        var published = 0;

        foreach (var domainEvent in budget.DomainEvents)
        {
            // The writer resolves the event type and the aggregate from the concrete payload type,
            // so each branch publishes with its own static type rather than through the interface.
            switch (BudgetEventTranslator.Translate(domainEvent))
            {
                case BudgetApprovedV1 approved:
                    _outbox.Publish(approved, budget.ProjectId, null, causationId, causationId);
                    published++;
                    break;

                case BudgetRevisedV1 revised:
                    _outbox.Publish(revised, budget.ProjectId, null, causationId, causationId);
                    published++;
                    break;

                default:
                    break;
            }
        }

        budget.ClearDomainEvents();
        return published;
    }
}
