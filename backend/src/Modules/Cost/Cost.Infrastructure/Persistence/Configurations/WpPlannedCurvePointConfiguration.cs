using Construction.Cost.Core.Domain.EarnedValue;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cost.Infrastructure.Persistence.Configurations;

internal sealed class WpPlannedCurvePointConfiguration : IEntityTypeConfiguration<WpPlannedCurvePoint>
{
    public void Configure(EntityTypeBuilder<WpPlannedCurvePoint> b)
    {
        b.ToTable("wp_planned_curve", CostDbContext.Schema);
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.PlannedPct).HasColumnType("numeric(7,4)");
        b.HasIndex(x => new { x.TenantId, x.BaselineId, x.WorkPackageId, x.PointDate }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.IsCurrent });
    }
}
