using Construction.Procurement.Core.Domain.GoodsReceipts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class ReturnNoteConfiguration : IEntityTypeConfiguration<ReturnNote>
{
    public void Configure(EntityTypeBuilder<ReturnNote> builder)
    {
        builder.ToTable("return_notes", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_return_notes_status", "status IN ('draft', 'posted', 'cancelled')");
            table.HasCheckConstraint("ck_return_notes_amount", "total_amount >= 0");
        });
        builder.HasKey(note => new { note.TenantId, note.Id }).HasName("pk_return_notes");
        builder.HasIndex(note => new { note.TenantId, note.ReturnNumber }).IsUnique()
            .HasFilter("return_number IS NOT NULL")
            .HasDatabaseName("ix_return_notes_tenant_number");
        builder.Property(note => note.Id).ValueGeneratedNever();
        builder.Property(note => note.TenantId).IsRequired();
        builder.Property(note => note.ReturnNumber).HasMaxLength(64).IsRequired(false);
        builder.Property(note => note.ProjectId).IsRequired();
        builder.Property(note => note.PurchaseOrderId).IsRequired();
        builder.Property(note => note.GoodsReceiptId).IsRequired();
        builder.Property(note => note.SupplierId).IsRequired();
        builder.Property(note => note.Status).HasConversion(new EnumToSnakeCaseConverter<ReturnNoteStatus>()).HasMaxLength(16).IsRequired();
        builder.Property(note => note.ReturnDate).IsRequired();
        builder.Property(note => note.Reason).HasMaxLength(500).IsRequired();
        builder.Property(note => note.Comment).HasMaxLength(2000);
        builder.Property(note => note.TotalAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(note => note.PostedAt);
        builder.Property(note => note.PostedBy);
        builder.Property(note => note.CancelledAt);
        builder.Property(note => note.CancelledBy);
        builder.Property(note => note.CancelReason).HasMaxLength(2000);
        builder.Property(note => note.CreatedAt).IsRequired();
        builder.Property(note => note.CreatedBy);
        builder.Property(note => note.UpdatedAt).IsRequired();
        builder.Property(note => note.UpdatedBy);
        builder.Property(note => note.RowVersion).IsRowVersion();
        builder.HasMany(note => note.Lines).WithOne().HasForeignKey(line => new { line.TenantId, line.ReturnNoteId })
            .HasPrincipalKey(note => new { note.TenantId, note.Id }).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<GoodsReceipt>().WithMany().HasForeignKey(note => new { note.TenantId, note.GoodsReceiptId })
            .HasPrincipalKey(receipt => new { receipt.TenantId, receipt.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(note => new { note.TenantId, note.ProjectId, note.Status, note.ReturnDate })
            .HasDatabaseName("ix_return_notes_tenant_project_status_date");
        builder.HasIndex(note => new { note.TenantId, note.GoodsReceiptId })
            .HasDatabaseName("ix_return_notes_tenant_receipt");
    }
}
