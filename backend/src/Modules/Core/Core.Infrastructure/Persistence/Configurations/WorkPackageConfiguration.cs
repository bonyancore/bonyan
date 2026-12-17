using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Core.Domain.Zones;
using Construction.Persistence.ValueConverters;
using Construction.Kernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class WorkPackageConfiguration : IEntityTypeConfiguration<WorkPackage>
{
    public void Configure(EntityTypeBuilder<WorkPackage> b)
    {
        b.ToTable("work_packages", CoreDbContext.Schema);

        b.HasKey(wp => wp.Id);
        b.Property(wp => wp.Id).ValueGeneratedNever();

        b.Property(wp => wp.TenantId)
            .HasConversion<TenantIdValueConverter>()
            .IsRequired();

        b.Property(wp => wp.ProjectId).IsRequired();
        b.Property(wp => wp.TradeId).IsRequired();
        b.Property(wp => wp.ZoneId);
        b.Property(wp => wp.ParentId);
        b.Property(wp => wp.Code).IsRequired();
        b.Property(wp => wp.NameAr).IsRequired();
        b.Property(wp => wp.NameEn).IsRequired();
        b.Property(wp => wp.IsTimeRelated).IsRequired();
        b.Property(wp => wp.DefaultUnitCode);
        b.Property(wp => wp.ResponsibleUserId);
        b.Property(wp => wp.SortOrder).IsRequired().HasDefaultValue(0);

        b.Property(wp => wp.Status)
            .IsRequired()
            .HasConversion(v => v.ToDbValue(), v => WorkPackageEnumExtensions.ParseWorkPackageStatus(v));

        b.Property(wp => wp.ProgressMethod)
            .IsRequired()
            .HasConversion(v => v.ToDbValue(), v => WorkPackageEnumExtensions.ParseProgressMethod(v));

        b.Property(wp => wp.CreatedAt).IsRequired();
        b.Property(wp => wp.UpdatedAt).IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        var statusValues = "'planned','active','on_hold','completed','archived'";
        var pmValues     = "'quantity','stage','milestone'";

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_work_packages_status",          $"status IN ({statusValues})");
            t.HasCheckConstraint("ck_work_packages_progress_method", $"progress_method IN ({pmValues})");
        });

        b.HasOne<Project>()
            .WithMany()
            .HasForeignKey(wp => new { wp.TenantId, wp.ProjectId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<WorkPackage>()
            .WithMany()
            .HasForeignKey(wp => wp.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<ProjectZone>()
            .WithMany()
            .HasForeignKey(wp => wp.ZoneId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Construction.Core.Core.Domain.Trades.TradeTemplateItem>()
            .WithMany()
            .HasForeignKey(wp => wp.TemplateItemId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(wp => new { wp.TenantId, wp.Id }).IsUnique();
        // BR-COR-32: one work package per template item and zone, archived ones included.
        b.HasIndex(wp => new { wp.TenantId, wp.ProjectId, wp.TemplateItemId, wp.ZoneId })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasFilter("template_item_id IS NOT NULL")
            .HasDatabaseName("ux_work_packages_template_item_zone");
        b.HasIndex(wp => new { wp.TenantId, wp.ProjectId, wp.Code }).IsUnique();
        b.HasIndex(wp => new { wp.TenantId, wp.ProjectId, wp.TradeId, wp.ZoneId })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasFilter("parent_id IS NULL AND status <> 'archived'");
        b.HasIndex(wp => new { wp.TenantId, wp.ProjectId, wp.Status });
        b.HasIndex(wp => new { wp.TenantId, wp.ProjectId, wp.TradeId });
        b.HasIndex(wp => new { wp.TenantId, wp.ResponsibleUserId });
    }
}


