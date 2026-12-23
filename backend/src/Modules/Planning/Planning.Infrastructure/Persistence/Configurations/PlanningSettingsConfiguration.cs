using Construction.Planning.Core.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Planning.Infrastructure.Persistence.Configurations;

internal sealed class PlanningSettingsConfiguration : IEntityTypeConfiguration<PlanningSettings>
{
    public void Configure(EntityTypeBuilder<PlanningSettings> b)
    {
        b.ToTable("planning_settings", PlanningDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_planning_settings_lock_hour",
                "daily_report_lock_hour BETWEEN 0 AND 23");
            table.HasCheckConstraint("ck_planning_settings_time_zone", "length(time_zone) BETWEEN 1 AND 100");
            table.HasCheckConstraint("ck_planning_settings_photo_threshold", "photo_required_min_delta_pct BETWEEN 0 AND 100");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TimeZone).HasMaxLength(100).IsRequired();
        b.Property(x => x.ProgressAllowOver100).HasDefaultValue(false).IsRequired();
        b.Property(x => x.VerificationRequired).HasDefaultValue(true).IsRequired();
        b.Property(x => x.PhotoRequiredForProgress).HasDefaultValue(true).IsRequired();
        b.Property(x => x.PhotoRequiredMinDeltaPct).HasColumnType("numeric(7,4)").HasDefaultValue(5m).IsRequired();
        b.Property(x => x.ProgressAllowOver100).HasColumnName("progress_allow_over_100").HasDefaultValue(false).IsRequired();
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.HasIndex(x => new { x.TenantId, x.ProjectId }).IsUnique()
            .HasDatabaseName("ux_planning_settings_tenant_project");
    }
}
