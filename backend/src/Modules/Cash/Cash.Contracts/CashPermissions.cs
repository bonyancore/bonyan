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
}
