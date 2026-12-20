using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class CommitmentConfiguration : IEntityTypeConfiguration<Commitment>
{
    public void Configure(EntityTypeBuilder<Commitment> builder)
    {
        builder.ToTable("commitments", CashDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_commitments_status", "status IN ('open','partially_settled','settled','cancelled')");
            t.HasCheckConstraint("ck_commitments_amounts", "original_amount > 0 AND remaining_amount >= 0 AND remaining_amount <= original_amount");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64).IsRequired();
        builder.Property(x => x.SourceId).HasColumnName("source_id").IsRequired(false);
        builder.Property(x => x.ReferenceNumber).HasColumnName("reference_number").HasMaxLength(64).IsRequired(false);
        builder.Property(x => x.CounterpartyName).HasColumnName("counterparty_name").HasMaxLength(200).IsRequired();
        builder.Property(x => x.CounterpartyPartyId).HasColumnName("counterparty_party_id").IsRequired(false);
        builder.Property(x => x.OriginalAmount).HasColumnName("original_amount").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.RemainingAmount).HasColumnName("remaining_amount").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.ExpectedDate).HasColumnName("expected_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(24).IsRequired();
        builder.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(1000).IsRequired(false);
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.ProjectId, x.Status })
            .HasDatabaseName("ix_commitments_project_status");

        builder.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId })
            .IsUnique()
            .HasFilter("source_id IS NOT NULL")
            .HasDatabaseName("uq_commitments_source");
    }
}
