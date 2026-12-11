using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class QuoteComparisonSnapshotLineConfiguration : IEntityTypeConfiguration<QuoteComparisonSnapshotLine>
{
    public void Configure(EntityTypeBuilder<QuoteComparisonSnapshotLine> builder)
    {
        builder.ToTable("rfq_comparison_snapshot_lines", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_rfq_comparison_snapshot_lines_row", "row_no > 0");
            table.HasCheckConstraint("ck_rfq_comparison_snapshot_lines_amounts", "landed_amount >= 0 AND credit_value_amount >= 0 AND advance_cost_amount >= 0 AND effective_amount >= 0");
        });
        builder.HasKey(line => new { line.TenantId, line.SnapshotId, line.Id });
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.TenantId).IsRequired();
        builder.Property(line => line.SnapshotId).IsRequired();
        builder.Property(line => line.QuoteId).IsRequired();
        builder.Property(line => line.RowNo).IsRequired();
        builder.Property(line => line.LandedAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.CreditValueAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.AdvanceCostAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.EffectiveAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.ReliabilityScore).HasPrecision(7, 4).IsRequired();
        builder.Property(line => line.CostScore).HasPrecision(7, 4);
        builder.Property(line => line.LeadTimeScore).HasPrecision(7, 4);
        builder.Property(line => line.TotalScore).HasPrecision(7, 4);
        builder.Property(line => line.ExclusionReason).HasMaxLength(48);
        builder.HasIndex(line => new { line.TenantId, line.SnapshotId, line.QuoteId }).IsUnique()
            .HasDatabaseName("ux_rfq_comparison_snapshot_lines_quote");
        builder.HasIndex(line => new { line.TenantId, line.SnapshotId, line.Rank }).IsUnique()
            .HasFilter("rank IS NOT NULL")
            .HasDatabaseName("ux_rfq_comparison_snapshot_lines_rank");
    }
}
