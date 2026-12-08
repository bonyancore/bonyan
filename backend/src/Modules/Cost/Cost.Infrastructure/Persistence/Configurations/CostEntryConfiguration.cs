using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Core.Domain.Ledger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cost.Infrastructure.Persistence.Configurations;

/// <summary>
/// The ledger table (CST-202, spec 08 §4.3). Append-only by construction: no updated-at columns, a
/// unique posting key, one reversal per entry, and checks that keep a measure, its kind and its sign in
/// agreement with the domain rules.
/// </summary>
internal sealed class CostEntryConfiguration : IEntityTypeConfiguration<CostEntry>
{
    public void Configure(EntityTypeBuilder<CostEntry> b)
    {
        b.ToTable("cost_entries", CostDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();

        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.ProjectId).IsRequired();
        b.Property(x => x.WorkPackageId);
        b.Property(x => x.CostCodeId);
        b.Property(x => x.CostCategory).HasMaxLength(30);

        b.Property(x => x.Measure)
            .HasConversion(
                measure => measure.ToWireName(),
                value => CostMeasureNames.Parse(value))
            .HasMaxLength(20)
            .IsRequired();

        b.Property(x => x.Kind)
            .HasColumnName("entry_kind")
            .HasConversion(
                kind => kind.ToWireName(),
                value => EntryKindNames.Parse(value))
            .HasMaxLength(40)
            .IsRequired();

        b.Property(x => x.Amount).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.FxRate).HasColumnType("numeric(18,8)").IsRequired();
        b.Property(x => x.AmountBase).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.VatAmountBase).HasColumnType("numeric(18,4)").HasDefaultValue(0m).IsRequired();

        b.Property(x => x.PostingDate).HasColumnType("date").IsRequired();
        b.Property(x => x.OriginalPostingDate).HasColumnType("date");
        b.Property(x => x.IsLatePosting).IsRequired();
        b.Property(x => x.PeriodId).IsRequired();

        b.Property(x => x.SourceType).HasMaxLength(60).IsRequired();
        b.Property(x => x.SourceId).IsRequired();
        b.Property(x => x.SourceLineId);
        b.Property(x => x.SourceVersion).IsRequired();
        b.Property(x => x.PostingKey).HasMaxLength(200).IsRequired();

        b.Property(x => x.ReversesEntryId);
        b.Property(x => x.GroupId);
        b.Property(x => x.Reason).HasMaxLength(500);

        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();

        // The ledger's idempotency: one row per producer identity, whatever the retry count.
        b.HasIndex(x => new { x.TenantId, x.PostingKey })
            .IsUnique()
            .HasDatabaseName("ux_cost_entries_tenant_posting_key");

        // One correction per entry; a second reversal is a bug, not a second row.
        b.HasIndex(x => x.ReversesEntryId)
            .IsUnique()
            .HasFilter("reverses_entry_id IS NOT NULL")
            .HasDatabaseName("ux_cost_entries_reverses_entry");

        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.WorkPackageId, x.CostCodeId, x.Measure })
            .HasDatabaseName("ix_cost_entries_tenant_project_wp_cc_measure");

        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.PeriodId, x.Measure })
            .HasDatabaseName("ix_cost_entries_tenant_project_period_measure");

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_cost_entries_measure",
                "measure IN ('committed','accrued','invoiced','paid')");
            t.HasCheckConstraint("ck_cost_entries_entry_kind",
                "entry_kind IN ('commitment','commitment_change','commitment_release'," +
                "'commitment_consumed','accrual','accrual_trueup','manual_accrual'," +
                "'accrual_auto_reversal','invoice','payment','backcharge','reversal','reclass')");
            t.HasCheckConstraint("ck_cost_entries_amount_nonzero", "amount <> 0");
            t.HasCheckConstraint("ck_cost_entries_sign",
                "sign(amount) = sign(amount_base)");
            t.HasCheckConstraint("ck_cost_entries_fx_rate", "fx_rate > 0");
            t.HasCheckConstraint("ck_cost_entries_vat", "vat_amount_base >= 0");
            t.HasCheckConstraint("ck_cost_entries_category",
                "cost_category IS NULL OR cost_category IN " +
                "('material','labour','subcontract','equipment','other','unclassified')");
            t.HasCheckConstraint("ck_cost_entries_source_version", "source_version >= 1");
        });
    }
}
