namespace Construction.Cash.Contracts;

/// <summary>Permission codes for the Cash module (Spec 10 §6).</summary>
public static class CashPermissions
{
    public const string ReceivableView   = "cash.receivable.view";
    public const string ReceivableCreate = "cash.receivable.create";
    public const string ReceivableUpdate = "cash.receivable.update";

    public const string PayableView   = "cash.payable.view";
    public const string PayableCreate = "cash.payable.create";
    public const string PayableUpdate = "cash.payable.update";

    public const string ForecastView = "cash.forecast.view";
}
