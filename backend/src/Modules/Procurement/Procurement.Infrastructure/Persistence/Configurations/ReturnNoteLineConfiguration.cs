using Construction.Procurement.Core.Domain.GoodsReceipts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class ReturnNoteLineConfiguration : IEntityTypeConfiguration<ReturnNoteLine>
{
    public void Configure(EntityTypeBuilder<ReturnNoteLine> builder)
    {
        builder.ToTable("return_note_lines", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_return_note_lines_values", "line_no > 0 AND quantity > 0 AND unit_price >= 0 AND line_amount >= 0");
        });
        builder.HasKey(line => new { line.TenantId, line.ReturnNoteId, line.Id }).HasName("pk_return_note_lines");
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.TenantId).IsRequired();
        builder.Property(line => line.ReturnNoteId).IsRequired();
        builder.Property(line => line.LineNo).IsRequired();
        builder.Property(line => line.GoodsReceiptLineId).IsRequired();
        builder.Property(line => line.PurchaseOrderLineId).IsRequired();
        builder.Property(line => line.PurchaseOrderLineNo).IsRequired();
        builder.Property(line => line.Quantity).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.UnitCode).HasMaxLength(32).IsRequired();
        builder.Property(line => line.UnitPrice).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.LineAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.Note).HasMaxLength(500);
        builder.HasIndex(line => new { line.TenantId, line.ReturnNoteId, line.LineNo }).IsUnique()
            .HasDatabaseName("ux_return_note_lines_tenant_note_line_no");
        builder.HasOne<GoodsReceiptLine>().WithMany().HasForeignKey(line => new { line.TenantId, line.GoodsReceiptLineId })
            .HasPrincipalKey(receiptLine => new { receiptLine.TenantId, receiptLine.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
