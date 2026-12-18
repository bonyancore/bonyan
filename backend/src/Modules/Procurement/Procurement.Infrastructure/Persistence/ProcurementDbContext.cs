using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Procurement.Core.Domain.PurchaseRequests;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Construction.Procurement.Core.Domain.Suppliers;
using Construction.Procurement.Core.Domain.GoodsReceipts;
using Construction.Procurement.Core.Domain.Payments;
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
    public DbSet<PurchaseOrderLineBalance> PurchaseOrderLineBalances => Set<PurchaseOrderLineBalance>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();
    public DbSet<GoodsReceiptAttachment> GoodsReceiptAttachments => Set<GoodsReceiptAttachment>();
    public DbSet<ReturnNote> ReturnNotes => Set<ReturnNote>();
    public DbSet<ReturnNoteLine> ReturnNoteLines => Set<ReturnNoteLine>();
    public DbSet<SupplierInvoice> SupplierInvoices => Set<SupplierInvoice>();
    public DbSet<SupplierInvoiceLine> SupplierInvoiceLines => Set<SupplierInvoiceLine>();
    public DbSet<PaymentBatch> PaymentBatches => Set<PaymentBatch>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<ProcurementBudgetLineReadModel> BudgetLines => Set<ProcurementBudgetLineReadModel>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ProcurementDbContext).Assembly);

        // The outbox table belongs to Platform and its migration creates it. Procurement maps it so
        // the transactional writer adds the row inside the Procurement transaction (PRC-408): the
        // purchase order and its event commit together or not at all.
        modelBuilder.Entity<OutboxMessage>(builder =>
        {
            builder.ToTable("outbox", "platform", t => t.ExcludeFromMigrations());
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Id).HasColumnName("id").IsRequired();
            builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
            builder.Property(x => x.AggregateType).HasColumnName("aggregate_type").IsRequired();
            builder.Property(x => x.AggregateId).HasColumnName("aggregate_id").IsRequired();
            builder.Property(x => x.AggregateVersion).HasColumnName("aggregate_version").IsRequired();
            builder.Property(x => x.Type).HasColumnName("type").IsRequired();
            builder.Property(x => x.Payload).HasColumnName("payload").HasColumnType("jsonb").IsRequired();
            builder.Property(x => x.OccurredAt).HasColumnName("occurred_at")
                .HasColumnType("timestamp with time zone").IsRequired();
            builder.Property(x => x.Attempts).HasColumnName("attempts").HasDefaultValue(0).IsRequired();
            builder.Property(x => x.NextAttemptAt).HasColumnName("next_attempt_at")
                .HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").IsRequired();
            builder.Property(x => x.LockedBy).HasColumnName("locked_by").IsRequired(false);
            builder.Property(x => x.LockedUntil).HasColumnName("locked_until")
                .HasColumnType("timestamp with time zone").IsRequired(false);
            builder.Property(x => x.DispatchedAt).HasColumnName("dispatched_at")
                .HasColumnType("timestamp with time zone").IsRequired(false);
            builder.Property(x => x.DeadAt).HasColumnName("dead_at")
                .HasColumnType("timestamp with time zone").IsRequired(false);
            builder.Property(x => x.CorrelationId).HasColumnName("correlation_id").IsRequired();
            builder.Property(x => x.CausationId).HasColumnName("causation_id").IsRequired(false);
            builder.Property(x => x.ActorId).HasColumnName("actor_id").IsRequired(false);
            builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired(false);
        });
    }
}
