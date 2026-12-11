using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Procurement.Core.Domain.PurchaseRequests;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Construction.Procurement.Core.Domain.Suppliers;
using Construction.Procurement.Core.Domain.GoodsReceipts;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Construction.Procurement.Infrastructure.ReadModels;
using Microsoft.EntityFrameworkCore;

namespace Construction.Procurement.Infrastructure.Persistence;

public sealed class ProcurementDbContext(
    DbContextOptions<ProcurementDbContext> options,
    ITenantContext tenantContext)
    : ModuleDbContext(options, Schema, tenantContext)
{
    public const string Schema = "procurement";

    public DbSet<PurchaseRequest> PurchaseRequests => Set<PurchaseRequest>();
    public DbSet<PurchaseRequestItem> PurchaseRequestLines => Set<PurchaseRequestItem>();
    public DbSet<WorkPackageReadModel> WorkPackages => Set<WorkPackageReadModel>();
    public DbSet<SupplierProfile> SupplierProfiles => Set<SupplierProfile>();
    public DbSet<Rfq> Rfqs => Set<Rfq>();
    public DbSet<RfqLine> RfqLines => Set<RfqLine>();
    public DbSet<RfqInvitation> RfqInvitations => Set<RfqInvitation>();
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<QuoteLine> QuoteLines => Set<QuoteLine>();
    public DbSet<QuoteComparisonSnapshot> QuoteComparisonSnapshots => Set<QuoteComparisonSnapshot>();
    public DbSet<QuoteComparisonSnapshotLine> QuoteComparisonSnapshotLines => Set<QuoteComparisonSnapshotLine>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderVersion> PurchaseOrderVersions => Set<PurchaseOrderVersion>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<PurchaseOrderDeliverySlot> PurchaseOrderDeliverySlots => Set<PurchaseOrderDeliverySlot>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();
    public DbSet<GoodsReceiptAttachment> GoodsReceiptAttachments => Set<GoodsReceiptAttachment>();
    public DbSet<SupplierInvoice> SupplierInvoices => Set<SupplierInvoice>();
    public DbSet<SupplierInvoiceLine> SupplierInvoiceLines => Set<SupplierInvoiceLine>();
    public DbSet<ProcurementBudgetLineReadModel> BudgetLines => Set<ProcurementBudgetLineReadModel>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ProcurementDbContext).Assembly);
    }
}
