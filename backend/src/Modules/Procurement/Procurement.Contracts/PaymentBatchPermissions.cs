namespace Construction.Procurement.Contracts;

public static class PaymentBatchPermissions
{
    public const string Create = "procurement.payment_batch.create";
    public const string View = "procurement.payment_batch.view";
    public const string Release = "procurement.payment_batch.release";
    public const string Execute = "procurement.payment_batch.execute";
    public const string Cancel = "procurement.payment_batch.cancel";
}
