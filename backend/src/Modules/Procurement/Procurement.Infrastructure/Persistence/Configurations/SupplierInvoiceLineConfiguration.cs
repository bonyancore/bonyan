using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class SupplierInvoiceLineConfiguration : IEntityTypeConfiguration<SupplierInvoiceLine>
{
    public void Configure(EntityTypeBuilder<SupplierInvoiceLine> builder)
    {
        builder.ToTable("supplier_invoice_lines", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_supplier_invoice_lines_values", "line_no > 0 AND quantity > 0 AND conversion_factor > 0 AND unit_price >= 0 AND tax_rate_pct BETWEEN 0 AND 100 AND line_amount >= 0 AND tax_amount >= 0 AND matchable_quantity >= 0 AND accrued_amount_matched >= 0");
            table.HasCheckConstraint("ck_supplier_invoice_lines_match_result", "match_result IN ('matched', 'within_tolerance', 'qty_over_received', 'qty_over_ordered', 'no_receipt', 'receipt_not_accepted', 'price_variance', 'unordered_item')");
        });
        builder.HasKey(item => new { item.TenantId, item.SupplierInvoiceId, item.Id });
        builder.HasAlternateKey(item => new { item.TenantId, item.Id }).HasName("ak_supplier_invoice_lines_tenant_id");
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.TenantId).IsRequired();
        builder.Property(item => item.SupplierInvoiceId).IsRequired();
        builder.Property(item => item.LineNo).IsRequired();
        builder.Property(item => item.PurchaseOrderLineId).IsRequired();
        builder.Property(item => item.PurchaseOrderLineNo).IsRequired();
        builder.Property(item => item.Description).HasMaxLength(500).IsRequired();
        builder.Property(item => item.Quantity).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.UnitCode).HasMaxLength(32).IsRequired();
        builder.Property(item => item.OriginalUnitCode).HasMaxLength(32);
        builder.Property(item => item.ConversionFactor).HasPrecision(18, 8).IsRequired();
        builder.Property(item => item.UnitPrice).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.TaxRatePct).HasPrecision(7, 4).IsRequired();
        builder.Property(item => item.LineAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.TaxAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.MatchResult).HasConversion(new EnumToSnakeCaseConverter<InvoiceMatchLineResult>()).HasMaxLength(32).IsRequired();
        builder.Property(item => item.MatchableQuantity).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.QuantityVariance).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.PriceVariancePct).HasPrecision(9, 4);
        builder.Property(item => item.AmountVariance).HasPrecision(18, 4).IsRequired();
        builder.Property(item => item.AccruedAmountMatched).HasPrecision(18, 4).IsRequired();
        builder.HasIndex(item => new { item.TenantId, item.SupplierInvoiceId, item.LineNo }).IsUnique()
            .HasDatabaseName("ux_supplier_invoice_lines_tenant_invoice_line_no");
        builder.HasOne<PurchaseOrderLine>().WithMany().HasForeignKey(item => new { item.TenantId, item.PurchaseOrderLineId })
            .HasPrincipalKey(item => new { item.TenantId, item.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
