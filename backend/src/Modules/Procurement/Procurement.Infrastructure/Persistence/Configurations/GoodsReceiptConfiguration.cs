using Construction.Procurement.Core.Domain.GoodsReceipts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class GoodsReceiptConfiguration : IEntityTypeConfiguration<GoodsReceipt>
{
    public void Configure(EntityTypeBuilder<GoodsReceipt> builder)
    {
        builder.ToTable("goods_receipts", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_goods_receipts_status", "status IN ('draft', 'posted', 'cancelled', 'reversed')");
            table.HasCheckConstraint("ck_goods_receipts_dates", "receipt_date <= CURRENT_DATE");
        });
        builder.HasKey(item => item.Id);
        builder.HasAlternateKey(item => new { item.TenantId, item.Id }).HasName("ak_goods_receipts_tenant_id");
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.TenantId).IsRequired();
        builder.Property(item => item.GrnNumber).HasMaxLength(64);
        builder.Property(item => item.ClientRef).IsRequired();
        builder.Property(item => item.ProjectId).IsRequired();
        builder.Property(item => item.PurchaseOrderId).IsRequired();
        builder.Property(item => item.PurchaseOrderVersionId).IsRequired();
        builder.Property(item => item.SupplierId).IsRequired();
        builder.Property(item => item.Status).HasConversion(new EnumToSnakeCaseConverter<GoodsReceiptStatus>()).HasMaxLength(24).IsRequired();
        builder.Property(item => item.ReceiptDate).IsRequired();
        builder.Property(item => item.DeliveryNoteNo).HasMaxLength(128);
        builder.Property(item => item.VehicleRef).HasMaxLength(128);
        builder.Property(item => item.ReceivedBy).IsRequired();
        builder.Property(item => item.SiteZoneId);
        builder.Property(item => item.PostedAt);
        builder.Property(item => item.PostedBy);
        builder.Property(item => item.ReversedAt);
        builder.Property(item => item.ReversedBy);
        builder.Property(item => item.ReversalReason).HasMaxLength(1000);
        builder.Property(item => item.OverToleranceReason).HasMaxLength(1000);
        builder.Property(item => item.DeviceCapturedAt);
        builder.Property(item => item.Comment).HasMaxLength(2000);
        builder.Property(item => item.CreatedAt).IsRequired();
        builder.Property(item => item.CreatedBy);
        builder.Property(item => item.UpdatedAt).IsRequired();
        builder.Property(item => item.UpdatedBy);
        builder.Property(item => item.RowVersion).IsRowVersion();
        builder.Ignore(item => item.PendingIntegrationEvents);
        builder.HasIndex(item => new { item.TenantId, item.ClientRef }).IsUnique().HasDatabaseName("ux_goods_receipts_tenant_client_ref");
        builder.HasIndex(item => new { item.TenantId, item.GrnNumber }).IsUnique()
            .HasFilter("grn_number IS NOT NULL").HasDatabaseName("ux_goods_receipts_tenant_number");
        builder.HasIndex(item => new { item.TenantId, item.PurchaseOrderId, item.Status }).HasDatabaseName("ix_goods_receipts_tenant_po_status");
        builder.HasIndex(item => new { item.TenantId, item.ProjectId, item.ReceiptDate }).HasDatabaseName("ix_goods_receipts_tenant_project_date");
        builder.HasIndex(item => new { item.TenantId, item.SupplierId, item.DeliveryNoteNo }).IsUnique()
            .HasFilter("status = 'posted' AND delivery_note_no IS NOT NULL")
            .HasDatabaseName("ux_goods_receipts_tenant_supplier_delivery_note_posted");
        builder.HasMany(item => item.Lines).WithOne().HasForeignKey(line => new { line.TenantId, line.GoodsReceiptId })
            .HasPrincipalKey(item => new { item.TenantId, item.Id }).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(item => item.Attachments).WithOne().HasForeignKey(attachment => new { attachment.TenantId, attachment.GoodsReceiptId })
            .HasPrincipalKey(item => new { item.TenantId, item.Id }).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Construction.Procurement.Core.Domain.PurchaseOrders.PurchaseOrder>().WithMany()
            .HasForeignKey(item => new { item.TenantId, item.PurchaseOrderId })
            .HasPrincipalKey(order => new { order.TenantId, order.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Construction.Procurement.Core.Domain.PurchaseOrders.PurchaseOrderVersion>().WithMany()
            .HasForeignKey(item => new { item.TenantId, item.PurchaseOrderVersionId })
            .HasPrincipalKey(version => new { version.TenantId, version.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
