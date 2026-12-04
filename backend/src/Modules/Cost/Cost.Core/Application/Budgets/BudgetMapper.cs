using Construction.Cost.Contracts;
using Construction.Cost.Core.Domain.Budgets;

namespace Construction.Cost.Core.Application.Budgets;

/// <summary>Maps budget data while omitting money values when the caller lacks permission.</summary>
public static class BudgetMapper
{
    public static BudgetDto ToDto(CostBudget budget, bool includeAmounts = true) => new(
        budget.Id,
        budget.ProjectId,
        budget.Number,
        budget.Version,
        budget.SupersedesId,
        budget.ChangeReason,
        budget.Status.ToString().ToLowerInvariant(),
        budget.IsCurrent,
        includeAmounts ? budget.TotalAmount : null,
        budget.Currency,
        budget.ApprovalInstanceId,
        unchecked((int)budget.RowVersion),
        budget.Lines.Select(line => ToDto(line, includeAmounts)).ToList());

    private static BudgetLineDto ToDto(CostBudgetLine line, bool includeAmounts) => new(
        line.Id,
        line.WorkPackageId,
        line.CostCodeId,
        includeAmounts ? line.Material : null,
        includeAmounts ? line.Labour : null,
        includeAmounts ? line.Subcontract : null,
        includeAmounts ? line.Equipment : null,
        includeAmounts ? line.Other : null,
        includeAmounts ? line.TotalAmount : null,
        line.BudgetQty,
        includeAmounts ? line.BudgetUnitRate : null,
        line.UnitCode,
        line.ReferenceStatus.ToString().ToLowerInvariant());
}
