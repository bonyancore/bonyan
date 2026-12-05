using Construction.Planning.Core.Domain.Progress;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Planning.Infrastructure.Persistence.Configurations;

internal sealed class WorkPackageStageConfiguration : IEntityTypeConfiguration<WorkPackageStage>
{
    public void Configure(EntityTypeBuilder<WorkPackageStage> b)
    {
        b.ToTable("work_package_stages", PlanningDbContext.Schema);
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.WeightPct).HasColumnType("numeric(7,4)");
        b.HasIndex(x => new { x.TenantId, x.WorkPackageId, x.StageNo }).IsUnique();
    }
}
