using Construction.Cost.Contracts;
using Construction.Cost.Core.Domain.Budgets;

namespace Construction.Cost.Core.Application.Budgets;

public static class BudgetMapper
{
    public static BudgetDto ToDto(CostBudget budget) => new(
        budget.Id,
        budget.ProjectId,
        budget.Number,
        budget.Version,
        budget.SupersedesId,
        budget.ChangeReason,
        budget.Status.ToString().ToLowerInvariant(),
        budget.IsCurrent,
        budget.TotalAmount,
        budget.Currency,
        budget.ApprovalInstanceId,
        unchecked((int)budget.RowVersion),
        budget.Lines.Select(ToDto).ToList());

    private static BudgetLineDto ToDto(CostBudgetLine line) => new(
        line.Id,
        line.WorkPackageId,
        line.CostCodeId,
        line.Material,
        line.Labour,
        line.Subcontract,
        line.Equipment,
        line.Other,
        line.TotalAmount,
        line.BudgetQty,
        line.BudgetUnitRate,
        line.UnitCode,
        line.ReferenceStatus.ToString().ToLowerInvariant());
}
