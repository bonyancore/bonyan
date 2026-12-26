using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class ReceivableFollowUpConfiguration : IEntityTypeConfiguration<ReceivableFollowUp>
{
    public void Configure(EntityTypeBuilder<ReceivableFollowUp> builder)
    {
        builder.ToTable("receivable_follow_ups", CashDbContext.Schema, t =>
            t.HasCheckConstraint(
                "ck_receivable_follow_ups_status",
                "status IN ('open','contacted','promised','resolved','cancelled')"));
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.ReceivableId).HasColumnName("receivable_id").IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(2000);
        builder.Property(x => x.NextFollowUpDate).HasColumnName("next_follow_up_date").HasColumnType("date");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.RowVersion).HasColumnName("row_version").IsRequired().IsConcurrencyToken();

        builder.HasIndex(x => new { x.TenantId, x.ReceivableId, x.CreatedAt })
            .HasDatabaseName("ix_receivable_follow_ups_tenant_receivable_time");
        builder.HasIndex(x => new { x.TenantId, x.NextFollowUpDate })
            .HasDatabaseName("ix_receivable_follow_ups_tenant_next_date");
    }
}
