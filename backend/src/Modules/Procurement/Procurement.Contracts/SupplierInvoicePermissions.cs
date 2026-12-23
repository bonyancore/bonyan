namespace Construction.Procurement.Contracts;

public static class SupplierInvoicePermissions
{
    public const string Create = "procurement.supplier_invoice.create";
    public const string View = "procurement.supplier_invoice.view";
    public const string Match = "procurement.supplier_invoice.match";
    public const string Dispute = "procurement.supplier_invoice.dispute";
    public const string Approve = "procurement.supplier_invoice.approve";
    public const string Post = "procurement.supplier_invoice.post";
    public const string Hold = "procurement.supplier_invoice.hold";
    public const string Reject = "procurement.supplier_invoice.reject";
    public const string AcceptVariance = "procurement.supplier_invoice.accept_variance";
    public const string ResolveDispute = "procurement.supplier_invoice.resolve_dispute";
}
