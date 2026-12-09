using Construction.Procurement.Core.Domain.GoodsReceipts;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class GoodsReceiptLineConfiguration : IEntityTypeConfiguration<GoodsReceiptLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> builder)
    {
        builder.ToTable("goods_receipt_lines", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_goods_receipt_lines_quantities",
                "line_no > 0 AND delivered_qty > 0 AND accepted_qty >= 0 AND rejected_qty >= 0 AND accepted_qty + rejected_qty = delivered_qty AND conversion_factor > 0");
            table.HasCheckConstraint("ck_goods_receipt_lines_amounts",
                "accepted_unit_price IS NULL OR accepted_unit_price >= 0");
            table.HasCheckConstraint("ck_goods_receipt_lines_tolerance_decision",
                "tolerance_decision IN ('within', 'over_accepted_with_permission', 'under_noted')");
        });
        builder.HasKey(item => new { item.TenantId, item.GoodsReceiptId, item.Id });
        builder.HasAlternateKey(item => new { item.TenantId, item.Id }).HasName("ak_goods_receipt_lines_tenant_id");
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.TenantId).IsRequired();
        builder.Property(item => item.GoodsReceiptId).IsRequired();
        builder.Property(item => item.LineNo).IsRequired();
        builder.Property(item => item.PurchaseOrderLineId).IsRequired();
        builder.Property(item => item.PurchaseOrderLineNo).IsRequired();
        builder.Property(item => item.DeliveredQty).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.AcceptedQty).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.RejectedQty).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.UnitCode).HasMaxLength(32).IsRequired();
        builder.Property(item => item.OriginalUnitCode).HasMaxLength(32);
        builder.Property(item => item.ConversionFactor).HasPrecision(18, 8).IsRequired();
        builder.Property(item => item.Condition).HasMaxLength(32).IsRequired();
        builder.Property(item => item.RejectionReason).HasMaxLength(1000);
        builder.Property(item => item.ToleranceDecision).HasConversion(new EnumToSnakeCaseConverter<GoodsReceiptToleranceDecision>()).HasMaxLength(40).IsRequired();
        builder.Property(item => item.AcceptedUnitPrice).HasPrecision(18, 4);
        builder.Property(item => item.AcceptedAmount).HasPrecision(18, 4);
        builder.Property(item => item.BatchRef).HasMaxLength(128);
        builder.Property(item => item.ExpiryDate);
        builder.Property(item => item.Note).HasMaxLength(2000);
        builder.HasIndex(item => new { item.TenantId, item.GoodsReceiptId, item.LineNo }).IsUnique().HasDatabaseName("ux_goods_receipt_lines_tenant_receipt_line_no");
        builder.HasIndex(item => new { item.TenantId, item.PurchaseOrderLineId }).HasDatabaseName("ix_goods_receipt_lines_tenant_po_line");
        builder.HasOne<PurchaseOrderLine>().WithMany().HasForeignKey(item => new { item.TenantId, item.PurchaseOrderLineId })
            .HasPrincipalKey(item => new { item.TenantId, item.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
