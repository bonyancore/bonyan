using Construction.Procurement.Core.Domain.GoodsReceipts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class GoodsReceiptAttachmentConfiguration : IEntityTypeConfiguration<GoodsReceiptAttachment>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptAttachment> builder)
    {
        builder.ToTable("goods_receipt_attachments", ProcurementDbContext.Schema);
        builder.HasKey(item => item.Id);
        builder.HasAlternateKey(item => new { item.TenantId, item.Id }).HasName("ak_goods_receipt_attachments_tenant_id");
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.TenantId).IsRequired();
        builder.Property(item => item.GoodsReceiptId).IsRequired();
        builder.Property(item => item.GoodsReceiptLineId);
        builder.Property(item => item.FileId).IsRequired();
        builder.Property(item => item.Kind).HasMaxLength(32).IsRequired();
        builder.Property(item => item.TakenAt);
        builder.Property(item => item.GpsJson).HasColumnType("jsonb");
        builder.HasIndex(item => new { item.TenantId, item.GoodsReceiptId, item.Kind }).HasDatabaseName("ix_goods_receipt_attachments_tenant_receipt_kind");
        builder.HasOne<GoodsReceiptLine>().WithMany().HasForeignKey(item => new { item.TenantId, item.GoodsReceiptLineId })
            .HasPrincipalKey(item => new { item.TenantId, item.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
