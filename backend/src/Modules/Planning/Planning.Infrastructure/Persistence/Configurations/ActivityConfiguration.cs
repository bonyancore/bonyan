using Construction.Planning.Core.Domain.Schedules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Planning.Infrastructure.Persistence.Configurations;

internal sealed class ActivityConfiguration : IEntityTypeConfiguration<Activity>
{
    public void Configure(EntityTypeBuilder<Activity> b)
    {
        b.ToTable("activities", PlanningDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_activities_type", "type IN ('task','milestone','summary')");
            table.HasCheckConstraint("ck_activities_duration", "duration_days >= 0");
            table.HasCheckConstraint("ck_activities_quantity", "planned_quantity IS NULL OR planned_quantity >= 0");
            table.HasCheckConstraint("ck_activities_quantity_unit_pair",
                "(planned_quantity IS NULL) = (unit_code IS NULL)");
            table.HasCheckConstraint("ck_activities_planned_dates",
                "planned_finish IS NULL OR planned_start IS NULL OR planned_finish >= planned_start");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.ScheduleId).IsRequired();
        b.Property(x => x.ProjectId).IsRequired();
        b.Property(x => x.WbsCode).HasMaxLength(100).IsRequired();
        b.Property(x => x.ActivityCode).HasMaxLength(100).IsRequired();
        b.Property(x => x.NameAr).HasMaxLength(300);
        b.Property(x => x.NameEn).HasMaxLength(300);
        b.Property(x => x.Type).HasConversion(type => type.ToWireValue(), value => ActivityTypeNames.Parse(value))
            .HasMaxLength(16).IsRequired();
        b.Property(x => x.DurationDays).IsRequired();
        b.Property(x => x.PlannedQuantity).HasColumnType("numeric(18,4)");
        b.Property(x => x.UnitCode).HasMaxLength(32);
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.HasAlternateKey(x => new { x.TenantId, x.ScheduleId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.ScheduleId, x.WbsCode }).IsUnique()
            .HasFilter("NOT is_deleted").HasDatabaseName("ux_activities_wbs");
        b.HasIndex(x => new { x.TenantId, x.ScheduleId, x.ActivityCode }).IsUnique()
            .HasFilter("NOT is_deleted").HasDatabaseName("ux_activities_code");
        b.HasIndex(x => new { x.TenantId, x.ScheduleId, x.ParentActivityId });

        b.HasOne<Activity>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ScheduleId, x.ParentActivityId })
            .HasPrincipalKey(x => new { x.TenantId, x.ScheduleId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
