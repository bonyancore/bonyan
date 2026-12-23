namespace Construction.Cash.Contracts;

/// <summary>Permission codes for the Cash module (Spec 10 §10).</summary>
public static class CashPermissions
{
    public const string ReceivableView   = "cash.receivable.view";
    public const string ReceivableManage = "cash.receivable.manage";

    public const string PayableView   = "cash.payable.view";
    public const string PayablePlan   = "cash.payable.plan";
    public const string PayablePropose = "cash.payable.propose";

    public const string ForecastView = "cash.forecast.view";

    public const string BankAccountView   = "cash.bank_account.view";
    public const string BankAccountManage = "cash.bank_account.manage";

    public const string ChequeView   = "cash.cheque.view";
    public const string ChequeManage = "cash.cheque.manage";

    public const string CommitmentView   = "cash.commitment.view";
    public const string CommitmentManage = "cash.commitment.manage";

    public const string PayrollView   = "cash.payroll.view";
    public const string PayrollManage = "cash.payroll.manage";

    public const string PlannedItemView   = "cash.planned_item.view";
    public const string PlannedItemManage = "cash.planned_item.manage";

    public const string PaymentProposalView   = "cash.payment_proposal.view";
    public const string PaymentProposalManage = "cash.payment_proposal.manage";
}
