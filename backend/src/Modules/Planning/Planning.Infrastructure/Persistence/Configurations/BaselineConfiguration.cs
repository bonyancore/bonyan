using Construction.Planning.Core.Domain.Baselines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Planning.Infrastructure.Persistence.Configurations;

internal sealed class BaselineConfiguration : IEntityTypeConfiguration<ScheduleBaseline>
{
    public void Configure(EntityTypeBuilder<ScheduleBaseline> b)
    {
        b.ToTable("baselines", PlanningDbContext.Schema);
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.BaselineNo).HasMaxLength(64).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Status).HasMaxLength(16).IsRequired();
        b.Property(x => x.ChangeReason).HasMaxLength(2000);
        b.Property(x => x.ReasonCategory).HasMaxLength(32);
        b.Property(x => x.WeightBasis).HasMaxLength(16);
        b.Property(x => x.ApprovedAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone");
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasMany(x => x.Activities).WithOne()
            .HasForeignKey(x => new { x.TenantId, x.BaselineId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        b.Navigation(x => x.Activities).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasMany(x => x.Curve).WithOne()
            .HasForeignKey(x => new { x.TenantId, x.BaselineId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
        b.Navigation(x => x.Curve).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class BaselineActivityConfiguration : IEntityTypeConfiguration<BaselineActivity>
{
    public void Configure(EntityTypeBuilder<BaselineActivity> b)
    {
        b.ToTable("baseline_activities", PlanningDbContext.Schema);
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.ActivityCode).HasMaxLength(64).IsRequired();
        b.Property(x => x.WbsCode).HasMaxLength(64).IsRequired();
        b.Property(x => x.ActivityType).HasMaxLength(16).IsRequired();
        b.Property(x => x.PlannedQuantity).HasColumnType("numeric(18,4)");
        b.Property(x => x.Weight).HasColumnType("numeric(18,6)");
    }
}

internal sealed class BaselineCurvePointConfiguration : IEntityTypeConfiguration<BaselineCurvePoint>
{
    public void Configure(EntityTypeBuilder<BaselineCurvePoint> b)
    {
        b.ToTable("baseline_planned_curve", PlanningDbContext.Schema);
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.PlannedPct).HasColumnType("numeric(7,4)");
    }
}
