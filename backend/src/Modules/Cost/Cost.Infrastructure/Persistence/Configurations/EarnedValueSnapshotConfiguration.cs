using Construction.Cost.Core.Domain.EarnedValue;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cost.Infrastructure.Persistence.Configurations;

/// <summary>
/// BR-CST-36: a stored calculation keeps its inputs, results and formula version. The table is
/// append-only (revoke plus trigger in the migration) and forced-RLS like every tenant table.
/// </summary>
internal sealed class EarnedValueSnapshotConfiguration : IEntityTypeConfiguration<EarnedValueSnapshot>
{
    public void Configure(EntityTypeBuilder<EarnedValueSnapshot> b)
    {
        b.ToTable("earned_value_snapshots", CostDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();

        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.ProjectId).IsRequired();
        b.Property(x => x.WorkPackageId);
        b.Property(x => x.StatusDate).IsRequired();
        b.Property(x => x.FormulaVersion).HasMaxLength(20).IsRequired();

        b.Property(x => x.BudgetId).IsRequired();
        b.Property(x => x.BudgetVersion).IsRequired();
        b.Property(x => x.BaselineId);
        b.Property(x => x.BaselineVersion);

        b.Property(x => x.Bac).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.PlannedPercent).HasColumnType("numeric(9,4)");
        b.Property(x => x.ProgressRecordId);
        b.Property(x => x.ProgressVersion);
        b.Property(x => x.ActualPercent).HasColumnType("numeric(9,4)").IsRequired();
        b.Property(x => x.AccruedCost).HasColumnType("numeric(18,4)").IsRequired();

        b.Property(x => x.Pv).HasColumnType("numeric(18,4)");
        b.Property(x => x.Ev).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.Cv).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.Sv).HasColumnType("numeric(18,4)");
        b.Property(x => x.Cpi).HasColumnType("numeric(9,8)");
        b.Property(x => x.Spi).HasColumnType("numeric(9,8)");

        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.CreatedBy);

        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.StatusDate })
            .HasDatabaseName("ix_earned_value_snapshots_tenant_project_date");

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_earned_value_snapshots_budget_version", "budget_version >= 1");
            t.HasCheckConstraint(
                "ck_earned_value_snapshots_percent",
                "actual_percent BETWEEN 0 AND 100 AND (planned_percent IS NULL OR planned_percent BETWEEN 0 AND 100)");
            t.HasCheckConstraint("ck_earned_value_snapshots_bac", "bac >= 0");
        });
    }
}
