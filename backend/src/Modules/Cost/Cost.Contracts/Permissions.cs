namespace Construction.Cost.Contracts;

public static class CostPermissions
{
    public const string BudgetView    = "cost.budget.view";
    public const string BudgetCreate  = "cost.budget.create";
    public const string BudgetUpdate  = "cost.budget.update";
    public const string BudgetSubmit  = "cost.budget.submit";
    public const string BudgetCancel  = "cost.budget.cancel";
    public const string BudgetApprove = "cost.budget.approve";
    public const string BudgetImport  = "cost.budget.import";

    /// <summary>
    /// Separates seeing a budget from seeing its money. A holder of <see cref="BudgetView"/> without
    /// this permission reads the structure (lines, work packages, cost codes, status) but every
    /// amount field comes back omitted, not zeroed (CST-201 field-level visibility).
    /// </summary>
    public const string BudgetViewAmounts = "cost.budget.view_amounts";
}
