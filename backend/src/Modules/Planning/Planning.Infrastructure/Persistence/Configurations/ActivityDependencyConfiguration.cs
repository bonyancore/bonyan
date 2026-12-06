using Construction.Planning.Core.Domain.Schedules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Planning.Infrastructure.Persistence.Configurations;

internal sealed class ActivityDependencyConfiguration : IEntityTypeConfiguration<ActivityDependency>
{
    public void Configure(EntityTypeBuilder<ActivityDependency> b)
    {
        b.ToTable("activity_dependencies", PlanningDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_activity_dependencies_type", "type IN ('fs','ss','ff','sf')");
            table.HasCheckConstraint("ck_activity_dependencies_lag", "lag_days BETWEEN -365 AND 365");
            table.HasCheckConstraint("ck_activity_dependencies_distinct_activities",
                "predecessor_activity_id <> successor_activity_id");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.ScheduleId).IsRequired();
        b.Property(x => x.ProjectId).IsRequired();
        b.Property(x => x.Type).HasConversion(type => type.ToWireValue(), value => DependencyTypeNames.Parse(value))
            .HasMaxLength(2).IsRequired();
        b.Property(x => x.LagDays).IsRequired();
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.HasIndex(x => new { x.TenantId, x.ScheduleId, x.PredecessorActivityId, x.SuccessorActivityId })
            .IsUnique().HasDatabaseName("ux_activity_dependencies_pair");
        b.HasIndex(x => new { x.TenantId, x.ScheduleId, x.SuccessorActivityId });

        b.HasOne<Activity>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ScheduleId, x.PredecessorActivityId })
            .HasPrincipalKey(x => new { x.TenantId, x.ScheduleId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Activity>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ScheduleId, x.SuccessorActivityId })
            .HasPrincipalKey(x => new { x.TenantId, x.ScheduleId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
