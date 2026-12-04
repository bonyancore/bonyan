using Construction.Cost.Contracts.Events;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Messaging;

namespace Construction.Cost.Core.Integration.Outbound;

/// <summary>
/// Translates the budget aggregate's domain events into the integration events other modules
/// subscribe to (spec 08 §8.1). This is the only place in Cost that constructs an integration
/// event, so the mapping from domain fact to published contract has exactly one definition.
/// </summary>
public static class BudgetEventTranslator
{
    /// <summary>
    /// Returns the integration event for a domain event, or <c>null</c> when the domain event has
    /// no published counterpart. Only approvals publish: reject, cancel and supersede are internal
    /// state changes (T-206e-I02).
    /// </summary>
    public static IIntegrationEvent? Translate(IBudgetDomainEvent domainEvent) => domainEvent switch
    {
        BudgetApproved approved => ToApproved(approved),
        BudgetRevised revised => ToRevised(revised),
        _ => null
    };

    private static BudgetApprovedV1 ToApproved(BudgetApproved approved) => new(
        approved.BudgetId,
        approved.ProjectId,
        approved.Version,
        approved.TotalAmount,
        approved.Currency,
        ToLines(approved.Lines));

    private static BudgetRevisedV1 ToRevised(BudgetRevised revised) => new(
        revised.BudgetId,
        revised.ProjectId,
        revised.Version,
        revised.PreviousVersion,
        BudgetRevisedV1.RevisionKind,
        revised.ChangeReason,
        revised.TotalAmount,
        revised.Currency,
        ToLines(revised.Lines));

    private static List<BudgetLineV1> ToLines(IReadOnlyList<BudgetLineSnapshot> lines) =>
        lines
            .Select(line => new BudgetLineV1(
                line.WorkPackageId,
                line.CostCodeId,
                line.TotalAmount,
                new BudgetCategoryAmountsV1(
                    line.Material,
                    line.Labour,
                    line.Subcontract,
                    line.Equipment,
                    line.Other),
                line.BudgetQty,
                line.UnitCode))
            .ToList();
}
