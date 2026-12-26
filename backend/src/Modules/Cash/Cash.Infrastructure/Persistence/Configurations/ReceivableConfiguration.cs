using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class ReceivableConfiguration : IEntityTypeConfiguration<Receivable>
{
    public void Configure(EntityTypeBuilder<Receivable> builder)
    {
        builder.ToTable("receivables", CashDbContext.Schema);
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.SourceType).HasColumnName("source_type").IsRequired().HasMaxLength(100);
        builder.Property(x => x.SourceId).HasColumnName("source_id").IsRequired();
        builder.Property(x => x.SourceVersion).HasColumnName("source_version").IsRequired();
        builder.Property(x => x.SourceParentId).HasColumnName("source_parent_id").IsRequired(false);
        builder.Property(x => x.ExpectedDate).HasColumnName("expected_date").IsRequired();
        builder.Property(x => x.AmountBase).HasColumnName("amount_base").HasColumnType("numeric(18,4)").IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").IsRequired().HasMaxLength(10);
        builder.Property(x => x.ProbabilityPct).HasColumnName("probability_pct").IsRequired();
        builder.Property(x => x.Confidence).HasColumnName("confidence").IsRequired().HasMaxLength(10);
        builder.Property(x => x.Received).HasColumnName("received").IsRequired();
        builder.Property(x => x.ReceivedDate).HasColumnName("received_date").IsRequired(false);
        builder.Property(x => x.ReceivedAmountBase).HasColumnName("received_amount_base").HasColumnType("numeric(18,4)").IsRequired(false);
        builder.Property(x => x.WrittenOff).HasColumnName("written_off").HasDefaultValue(false).IsRequired();
        builder.Property(x => x.WrittenOffDate).HasColumnName("written_off_date").HasColumnType("date");
        builder.Property(x => x.WrittenOffAmountBase).HasColumnName("written_off_amount_base").HasColumnType("numeric(18,4)");
        builder.Property(x => x.WriteOffReason).HasColumnName("write_off_reason").HasMaxLength(2000);
        builder.Property(x => x.Notes).HasColumnName("notes").IsRequired(false).HasMaxLength(2000);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired();
        builder.Property(x => x.RowVersion).HasColumnName("row_version").IsRequired().IsConcurrencyToken();

        builder.HasIndex(x => new { x.TenantId, x.SourceId, x.SourceType }).IsUnique()
            .HasDatabaseName("uq_receivables_tenant_source");
        builder.HasIndex(x => new { x.TenantId, x.ProjectId, x.ExpectedDate })
            .HasDatabaseName("ix_receivables_tenant_project_date");
    }
}
