using Construction.Procurement.Core.Domain.PurchaseOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.ToTable("purchase_order_lines", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_purchase_order_lines_values", "line_no > 0 AND quantity > 0 AND unit_price >= 0 AND discount_pct BETWEEN 0 AND 100 AND vat_rate_pct BETWEEN 0 AND 100 AND lead_time_days >= 0");
        });
        builder.HasKey(line => new { line.TenantId, line.PurchaseOrderVersionId, line.Id });
        builder.HasAlternateKey(line => new { line.TenantId, line.Id }).HasName("ak_purchase_order_lines_tenant_id");
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.TenantId).IsRequired();
        builder.Property(line => line.PurchaseOrderVersionId).IsRequired();
        builder.Property(line => line.LineNo).IsRequired();
        builder.Property(line => line.PurchaseRequestLineId);
        builder.Property(line => line.QuoteLineId);
        builder.Property(line => line.MaterialId);
        builder.Property(line => line.Description).HasMaxLength(500).IsRequired();
        builder.Property(line => line.Quantity).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.UnitCode).HasMaxLength(32).IsRequired();
        builder.Property(line => line.UnitPrice).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.DiscountPct).HasPrecision(7, 4).IsRequired();
        builder.Property(line => line.VatRatePct).HasPrecision(7, 4).IsRequired();
        builder.Property(line => line.LineAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.LineVatAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.WorkPackageId).IsRequired();
        builder.Property(line => line.CostCodeId).IsRequired();
        builder.Property(line => line.NeededByDate).IsRequired();
        builder.Property(line => line.LeadTimeDays).IsRequired();
        builder.Property(line => line.ReceiptRequired).IsRequired();
        builder.HasMany(line => line.Schedule).WithOne().HasForeignKey(slot => new { slot.TenantId, slot.PurchaseOrderLineId })
            .HasPrincipalKey(line => new { line.TenantId, line.Id }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(line => new { line.TenantId, line.PurchaseOrderVersionId, line.LineNo }).IsUnique()
            .HasDatabaseName("ux_purchase_order_lines_tenant_version_line_no");
    }
}
