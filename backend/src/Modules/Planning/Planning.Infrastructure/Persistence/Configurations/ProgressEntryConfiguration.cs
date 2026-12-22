using Construction.Planning.Core.Domain.Progress;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Planning.Infrastructure.Persistence.Configurations;

internal sealed class ProgressEntryConfiguration : IEntityTypeConfiguration<ProgressEntry>
{
    public void Configure(EntityTypeBuilder<ProgressEntry> b)
    {
        b.ToTable("progress_entries", PlanningDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_progress_entry_method", "method IN ('quantity','stage','milestone')");
            table.HasCheckConstraint("ck_progress_entry_status", "status IN ('entered','verified','rejected','superseded')");
            table.HasCheckConstraint("ck_progress_entry_percentage", "reported_pct BETWEEN 0 AND 100 AND (verified_pct IS NULL OR verified_pct BETWEEN 0 AND 100)");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.EntryNo).HasMaxLength(64).IsRequired();
        b.Property(x => x.Method).HasMaxLength(16).IsRequired();
        b.Property(x => x.Status).HasMaxLength(16).IsRequired();
        b.Property(x => x.UnitCode).HasMaxLength(32);
        b.Property(x => x.Reason).HasMaxLength(4000);
        b.Property(x => x.QuantityDone).HasColumnType("numeric(18,4)");
        b.Property(x => x.CumulativeQuantity).HasColumnType("numeric(18,4)");
        b.Property(x => x.VerifiedQty).HasColumnType("numeric(18,4)");
        b.Property(x => x.ReportedPct).HasColumnType("numeric(7,4)");
        b.Property(x => x.VerifiedPct).HasColumnType("numeric(7,4)");
        b.Property(x => x.StageLinesJson).HasColumnType("jsonb").IsRequired();
        b.Ignore(x => x.StageLines);
        b.Property(x => x.PhotoFileIdsJson).HasColumnType("jsonb").IsRequired();
        b.Ignore(x => x.PhotoFileIds);
        b.Property(x => x.AutoVerified).HasDefaultValue(false).IsRequired();
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.Status, x.EntryDate }).HasDatabaseName("ix_progress_entries_tenant_project_status_date");
        b.HasIndex(x => new { x.TenantId, x.EntryNo }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ActivityId, x.EntryDate }).HasDatabaseName("ix_progress_entries_tenant_activity_date");
    }
}
