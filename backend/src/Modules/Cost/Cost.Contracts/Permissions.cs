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

    // Periods (CST-205)

    public const string PeriodView = "cost.period.view";
    public const string PeriodPrepare = "cost.period.prepare";
    public const string PeriodClose = "cost.period.close";

    /// <summary>
    /// Reopening a closed period is the one action that lets postings land in a month somebody already
    /// signed off, so it carries its own permission and is marked sensitive.
    /// </summary>
    public const string PeriodReopen = "cost.period.reopen";

    // Ledger (CST-202)

    /// <summary>
    /// Reading the ledger and its per-measure summary. There is no write permission: postings arrive
    /// from other modules' events, never from a browser.
    /// </summary>
    public const string LedgerView = "cost.ledger.view";
}
