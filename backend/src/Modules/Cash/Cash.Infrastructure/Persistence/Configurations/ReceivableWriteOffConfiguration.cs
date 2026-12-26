using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class ReceivableWriteOffConfiguration : IEntityTypeConfiguration<ReceivableWriteOff>
{
    public void Configure(EntityTypeBuilder<ReceivableWriteOff> builder)
    {
        builder.ToTable("receivable_write_offs", CashDbContext.Schema, t =>
            t.HasCheckConstraint(
                "ck_receivable_write_offs_status",
                "status IN ('pending','approved','rejected','executed')"));
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.ReceivableId).HasColumnName("receivable_id").IsRequired();
        builder.Property(x => x.AmountBase).HasColumnName("amount_base").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(2000).IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
        builder.Property(x => x.ApprovalInstanceId).HasColumnName("approval_instance_id");
        builder.Property(x => x.RequestedBy).HasColumnName("requested_by").IsRequired();
        builder.Property(x => x.RequestedAt).HasColumnName("requested_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.DecidedBy).HasColumnName("decided_by");
        builder.Property(x => x.DecidedAt).HasColumnName("decided_at").HasColumnType("timestamp with time zone");
        builder.Property(x => x.DecisionComment).HasColumnName("decision_comment").HasMaxLength(2000);
        builder.Property(x => x.ExecutedBy).HasColumnName("executed_by");
        builder.Property(x => x.ExecutedAt).HasColumnName("executed_at").HasColumnType("timestamp with time zone");
        builder.Property(x => x.RowVersion).HasColumnName("row_version").IsRequired().IsConcurrencyToken();

        builder.HasIndex(x => new { x.TenantId, x.ReceivableId, x.Status })
            .HasDatabaseName("ix_receivable_write_offs_tenant_receivable_status");
        builder.HasIndex(x => new { x.TenantId, x.ApprovalInstanceId })
            .IsUnique()
            .HasFilter("approval_instance_id IS NOT NULL")
            .HasDatabaseName("ux_receivable_write_offs_approval_instance");
    }
}
