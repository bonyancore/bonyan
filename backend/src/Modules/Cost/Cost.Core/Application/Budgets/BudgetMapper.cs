using Construction.Cost.Contracts;
using Construction.Cost.Core.Domain.Budgets;

namespace Construction.Cost.Core.Application.Budgets;

/// <summary>
/// Maps the aggregate to the wire DTO. Amount visibility is a parameter, not a post-processing step:
/// a caller without <c>cost.budget.view_amounts</c> gets <c>null</c> money fields, which the JSON
/// serializer omits, so the figures never reach the response body.
/// </summary>
public static class BudgetMapper
{
    /// <summary>Full projection, including every amount.</summary>
    public static BudgetDto ToDto(CostBudget budget) => ToDto(budget, includeAmounts: true);

    /// <summary>
    /// Projects the budget, hiding the money fields when <paramref name="includeAmounts"/> is false.
    /// </summary>
    public static BudgetDto ToDto(CostBudget budget, bool includeAmounts) => new(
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
        includeAmounts ? line.BudgetQty : null,
        includeAmounts ? line.BudgetUnitRate : null,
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
