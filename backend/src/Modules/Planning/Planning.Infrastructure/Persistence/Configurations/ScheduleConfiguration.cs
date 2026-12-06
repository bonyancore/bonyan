using Construction.Planning.Core.Domain.Schedules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Planning.Infrastructure.Persistence.Configurations;

internal sealed class ScheduleConfiguration : IEntityTypeConfiguration<Schedule>
{
    public void Configure(EntityTypeBuilder<Schedule> b)
    {
        b.ToTable("schedules", PlanningDbContext.Schema);
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.ProjectId).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.StartDate).IsRequired();
        b.Property(x => x.DataDate).IsRequired();
        b.Property(x => x.Status)
            .HasConversion(status => status == ScheduleStatus.Active ? "active" : "frozen",
                value => value == "active" ? ScheduleStatus.Active : ScheduleStatus.Frozen)
            .HasMaxLength(16).IsRequired();
        b.Property(x => x.Revision).IsRequired();
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.ProjectId });
        b.HasIndex(x => new { x.TenantId, x.ProjectId }).IsUnique().HasDatabaseName("ux_schedules_tenant_project");
        b.ToTable(table => table.HasCheckConstraint("ck_schedules_data_date", "data_date >= start_date"));
        b.HasMany(x => x.Activities).WithOne()
            .HasForeignKey(x => new { x.TenantId, x.ScheduleId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.ProjectId })
            .OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Activities).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasMany(x => x.Dependencies).WithOne()
            .HasForeignKey(x => new { x.TenantId, x.ScheduleId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.ProjectId })
            .OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Dependencies).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
