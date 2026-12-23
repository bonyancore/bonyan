using Construction.Procurement.Core.Domain.PurchaseOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("purchase_orders", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_purchase_orders_status", "status IN ('draft', 'pending_approval', 'approved', 'issued', 'acknowledged', 'partly_received', 'received', 'invoiced', 'paid', 'cancelled', 'closed')");
            table.HasCheckConstraint("ck_purchase_orders_origin", "origin IN ('manual', 'purchase_request', 'rfq_award')");
        });
        builder.HasKey(order => new { order.TenantId, order.Id }).HasName("pk_purchase_orders");
        builder.HasAlternateKey(order => new { order.TenantId, order.PoNumber }).HasName("ak_purchase_orders_tenant_po_number");
        builder.Property(order => order.Id).ValueGeneratedNever();
        builder.Property(order => order.TenantId).IsRequired();
        builder.Property(order => order.PoNumber).HasMaxLength(64).IsRequired();
        builder.Property(order => order.ProjectId).IsRequired();
        builder.Property(order => order.SupplierId).IsRequired();
        builder.Property(order => order.Origin).HasConversion(new EnumToSnakeCaseConverter<PurchaseOrderOrigin>()).HasMaxLength(24).IsRequired();
        builder.Property(order => order.Status).HasConversion(new EnumToSnakeCaseConverter<PurchaseOrderStatus>()).HasMaxLength(24).IsRequired();
        builder.Property(order => order.SourcePurchaseRequestId);
        builder.Property(order => order.SourceRfqId);
        builder.Property(order => order.SourceQuoteId);
        builder.Property(order => order.ApprovalInstanceId);
        builder.Property(order => order.SubmittedBy);
        builder.Property(order => order.ApprovedBy);
        builder.Property(order => order.ApprovedAt);
        builder.Property(order => order.IssuedAt);
        builder.Property(order => order.IssuedBy);
        builder.Property(order => order.CancelReason);
        builder.Property(order => order.CreatedAt).IsRequired();
        builder.Property(order => order.CreatedBy);
        builder.Property(order => order.UpdatedAt).IsRequired();
        builder.Property(order => order.UpdatedBy);
        builder.Property(order => order.RowVersion).IsRowVersion();
        builder.Ignore(order => order.CurrentVersion);
        builder.Ignore(order => order.PendingVersion);
        builder.Ignore(order => order.PendingIntegrationEvents);
        builder.HasIndex(order => new { order.TenantId, order.ProjectId, order.Status, order.CreatedAt })
            .HasDatabaseName("ix_purchase_orders_tenant_project_status_created");
        builder.HasMany(order => order.Versions).WithOne().HasForeignKey(version => new { version.TenantId, version.PurchaseOrderId })
            .HasPrincipalKey(order => new { order.TenantId, order.Id }).OnDelete(DeleteBehavior.Cascade);
    }
}
