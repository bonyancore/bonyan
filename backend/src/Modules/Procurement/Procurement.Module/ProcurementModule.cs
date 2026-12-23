using Construction.Modules;
using Construction.Procurement.Infrastructure;
using Construction.Procurement.Infrastructure.Persistence;
using Construction.Procurement.Api;
using Construction.Procurement.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Procurement;

public sealed class ProcurementModule : IModule
{
    public string Code => "procurement";

    public IReadOnlyCollection<PermissionDefinition> Permissions =>
    [
        new(PurchaseRequestPermissions.Create, "Create and submit purchase requests"),
        new(PurchaseRequestPermissions.View, "View purchase requests"),
        new(PurchaseRequestPermissions.ViewPrice, "View estimated purchase prices"),
        new(PurchaseOrderPermissions.Create, "Create, edit and submit purchase orders"),
        new(PurchaseOrderPermissions.View, "View purchase orders"),
        new(PurchaseOrderPermissions.Issue, "Issue approved purchase orders"),
        new(PurchaseOrderPermissions.Amend, "Amend issued purchase orders"),
        new(PurchaseOrderPermissions.Cancel, "Cancel purchase orders"),
        new(RfqPermissions.Create, "Create RFQs from approved purchase requests"),
        new(RfqPermissions.View, "View RFQs, quotes and comparisons"),
        new(RfqPermissions.Invite, "Invite suppliers to RFQs"),
        new(RfqPermissions.CaptureQuote, "Capture and revise supplier quotes"),
        new(RfqPermissions.CaptureLateQuote, "Capture supplier quotes after the deadline"),
        new(RfqPermissions.Close, "Close, extend or reopen RFQs"),
        new(RfqPermissions.Award, "Freeze comparisons and award RFQs"),
        new(RfqPermissions.Cancel, "Cancel RFQs"),
        new(PaymentBatchPermissions.Create, "Create and submit payment batches"),
        new(PaymentBatchPermissions.View, "View payment batches"),
        new(PaymentBatchPermissions.Release, "Release an approved payment batch"),
        new(PaymentBatchPermissions.Execute, "Record payment execution and reversal"),
        new(PaymentBatchPermissions.Cancel, "Cancel payment batches"),
        new(SupplierPermissions.View, "View supplier profiles"),
        new(SupplierPermissions.Manage, "Manage supplier profiles"),
        new(SupplierPermissions.OverrideStatus, "Override supplier status restrictions"),
        new(GoodsReceiptPermissions.Create, "Create goods receipt drafts"),
        new(GoodsReceiptPermissions.View, "View goods receipts"),
        new(GoodsReceiptPermissions.Edit, "Edit goods receipt drafts"),
        new(GoodsReceiptPermissions.Post, "Post goods receipts"),
        new(GoodsReceiptPermissions.Reverse, "Reverse posted goods receipts"),
        new(GoodsReceiptPermissions.AcceptOverTolerance, "Accept deliveries over PO tolerance"),
        new(SupplierInvoicePermissions.Create, "Register supplier invoices"),
        new(SupplierInvoicePermissions.View, "View supplier invoices"),
        new(SupplierInvoicePermissions.Match, "Match supplier invoices"),
        new(SupplierInvoicePermissions.Dispute, "Dispute supplier invoices"),
        new(SupplierInvoicePermissions.Approve, "Submit invoices for approval"),
        new(SupplierInvoicePermissions.Post, "Post approved supplier invoices"),
        new(SupplierInvoicePermissions.Hold, "Hold or release supplier invoices"),
        new(SupplierInvoicePermissions.Reject, "Reject or cancel supplier invoices")
    ];

    public IReadOnlyCollection<MigrationInfo> Migrations =>
    [
        new(ProcurementDbContext.Schema, typeof(ProcurementDbContext))
    ];

    public void AddServices(IServiceCollection services, IConfiguration config)
    {
        services.AddProcurementInfrastructure(config);
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPurchaseRequestEndpoints();
        app.MapPurchaseOrderEndpoints();
        app.MapRfqEndpoints();
        app.MapPaymentBatchEndpoints();
        app.MapSupplierEndpoints();
        app.MapGoodsReceiptEndpoints();
        app.MapReturnNoteEndpoints();
        app.MapSupplierInvoiceEndpoints();
    }
}
