using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class ReceivableReceiptConfiguration : IEntityTypeConfiguration<ReceivableReceipt>
{
    public void Configure(EntityTypeBuilder<ReceivableReceipt> builder)
    {
        builder.ToTable("receivable_receipts", CashDbContext.Schema);
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.ReceivableId).HasColumnName("receivable_id").IsRequired();
        builder.Property(x => x.ReceivedDate).HasColumnName("received_date").IsRequired();
        builder.Property(x => x.AmountBase).HasColumnName("amount_base").HasColumnType("numeric(18,4)").IsRequired();
        builder.Property(x => x.ActorId).HasColumnName("actor_id").IsRequired();
        builder.Property(x => x.Notes).HasColumnName("notes").IsRequired(false).HasMaxLength(1000);
        builder.Property(x => x.OccurredAt).HasColumnName("occurred_at").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.ReceivableId, x.OccurredAt })
            .HasDatabaseName("ix_receivable_receipts_tenant_receivable_time");
    }
}
