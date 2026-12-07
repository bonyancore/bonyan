using Construction.Procurement.Infrastructure.ReadModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class WorkPackageReadModelConfiguration : IEntityTypeConfiguration<WorkPackageReadModel>
{
    public void Configure(EntityTypeBuilder<WorkPackageReadModel> builder)
    {
        builder.ToTable("rm_work_packages", ProcurementDbContext.Schema);
        builder.HasKey(item => new { item.TenantId, item.WorkPackageId });
        builder.Property(item => item.TenantId).IsRequired();
        builder.Property(item => item.WorkPackageId).ValueGeneratedNever();
        builder.Property(item => item.ProjectId).IsRequired();
        builder.Property(item => item.TradeId).IsRequired();
        builder.Property(item => item.ZoneId);
        builder.Property(item => item.Code).IsRequired();
        builder.Property(item => item.NameAr).IsRequired();
        builder.Property(item => item.Status).HasMaxLength(32).IsRequired();
        builder.Property(item => item.ProgressMethod).HasMaxLength(32).IsRequired();
        builder.Property(item => item.IsTimeRelated).IsRequired();
        builder.HasIndex(item => new { item.TenantId, item.ProjectId, item.Code })
            .HasDatabaseName("ix_procurement_rm_work_packages_tenant_project_code");
    }
}
