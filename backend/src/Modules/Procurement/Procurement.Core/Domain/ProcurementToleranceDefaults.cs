namespace Construction.Procurement.Core.Domain;

/// <summary>
/// Default tolerances from Notion 06 §4.10. Tenant-level settings can override these values once
/// the Procurement settings surface is available; consumers must never silently treat a missing
/// configuration as zero tolerance.
/// </summary>
public static class ProcurementToleranceDefaults
{
    public const decimal ReceiptOverDeliveryPct = 5m;
    public const decimal ReceiptUnderDeliveryPct = 5m;
    public const decimal InvoiceQuantityPct = 1m;
    public const decimal InvoicePricePct = 2m;
    public const decimal InvoiceAmount = 100m;
}
