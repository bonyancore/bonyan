using Construction.Procurement.Core.Domain.PurchaseOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class PurchaseOrderVersionConfiguration : IEntityTypeConfiguration<PurchaseOrderVersion>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderVersion> builder)
    {
        builder.ToTable("purchase_order_versions", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_purchase_order_versions_number", "version_no > 0 AND credit_days >= 0");
            table.HasCheckConstraint("ck_purchase_order_versions_status", "status IN ('draft', 'pending_approval', 'approved', 'issued', 'superseded', 'cancelled')");
            table.HasCheckConstraint("ck_purchase_order_versions_amounts", "fx_rate > 0 AND header_discount_amount >= 0 AND transport_amount >= 0 AND other_charges_amount >= 0 AND transport_vat_rate_pct BETWEEN 0 AND 100 AND subtotal_amount >= 0 AND vat_amount >= 0 AND total_amount >= 0 AND base_total_amount >= 0");
        });
        builder.HasKey(version => new { version.TenantId, version.PurchaseOrderId, version.VersionNo });
        builder.HasAlternateKey(version => new { version.TenantId, version.Id }).HasName("ak_purchase_order_versions_tenant_id");
        builder.Property(version => version.Id).ValueGeneratedNever();
        builder.Property(version => version.TenantId).IsRequired();
        builder.Property(version => version.PurchaseOrderId).IsRequired();
        builder.Property(version => version.VersionNo).IsRequired();
        builder.Property(version => version.Status).HasConversion(new EnumToSnakeCaseConverter<PurchaseOrderVersionStatus>()).HasMaxLength(24).IsRequired();
        builder.Property(version => version.OrderDate).IsRequired();
        builder.Property(version => version.Currency).HasMaxLength(3).IsRequired();
        builder.Property(version => version.PaymentTermsCode).HasMaxLength(64);
        builder.Property(version => version.CreditDays).IsRequired();
        builder.Property(version => version.FxRate).HasPrecision(18, 8).IsRequired();
        builder.Property(version => version.HeaderDiscountAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(version => version.TransportAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(version => version.OtherChargesAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(version => version.TransportVatRatePct).HasPrecision(7, 4).IsRequired();
        builder.Property(version => version.SubtotalAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(version => version.VatAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(version => version.TotalAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(version => version.BaseTotalAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(version => version.BudgetDecision).HasConversion(new EnumToSnakeCaseConverter<ProcurementBudgetDecision>()).HasMaxLength(24).IsRequired();
        builder.Property(version => version.BudgetReason);
        builder.Property(version => version.ApprovedBy);
        builder.Property(version => version.ApprovedAt);
        builder.Property(version => version.ChangeReason);
        builder.Property(version => version.CreatedAt).IsRequired();
        builder.HasMany(version => version.Lines).WithOne().HasForeignKey(line => new { line.TenantId, line.PurchaseOrderVersionId })
            .HasPrincipalKey(version => new { version.TenantId, version.Id }).OnDelete(DeleteBehavior.Cascade);
    }
}
