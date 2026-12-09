using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class QuoteComparisonSnapshotConfiguration : IEntityTypeConfiguration<QuoteComparisonSnapshot>
{
    public void Configure(EntityTypeBuilder<QuoteComparisonSnapshot> builder)
    {
        builder.ToTable("rfq_comparison_snapshots", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_rfq_comparison_weights", "cost_weight >= 0 AND lead_time_weight >= 0 AND reliability_weight >= 0 AND cost_weight + lead_time_weight + reliability_weight = 100");
            table.HasCheckConstraint("ck_rfq_comparison_financing_rate", "financing_rate_monthly_pct >= 0");
        });
        builder.HasKey(snapshot => new { snapshot.TenantId, snapshot.Id });
        builder.HasAlternateKey(snapshot => new { snapshot.TenantId, snapshot.RfqId })
            .HasName("ak_rfq_comparison_snapshots_tenant_rfq");
        builder.Property(snapshot => snapshot.Id).ValueGeneratedNever();
        builder.Property(snapshot => snapshot.TenantId).IsRequired();
        builder.Property(snapshot => snapshot.RfqId).IsRequired();
        builder.Property(snapshot => snapshot.FormulaVersion).HasMaxLength(32).IsRequired();
        builder.Property(snapshot => snapshot.FinancingRateMonthlyPct).HasPrecision(7, 4).IsRequired();
        builder.Property(snapshot => snapshot.CostWeight).HasPrecision(7, 4).IsRequired();
        builder.Property(snapshot => snapshot.LeadTimeWeight).HasPrecision(7, 4).IsRequired();
        builder.Property(snapshot => snapshot.ReliabilityWeight).HasPrecision(7, 4).IsRequired();
        builder.Property(snapshot => snapshot.FrozenAt).IsRequired();
        builder.HasMany(snapshot => snapshot.Lines).WithOne().HasForeignKey(line => new { line.TenantId, line.SnapshotId })
            .HasPrincipalKey(snapshot => new { snapshot.TenantId, snapshot.Id }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(snapshot => new { snapshot.TenantId, snapshot.RfqId }).IsUnique()
            .HasDatabaseName("ux_rfq_comparison_snapshots_tenant_rfq");
    }
}
