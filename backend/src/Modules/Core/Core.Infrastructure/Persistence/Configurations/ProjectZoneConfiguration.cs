using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Zones;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class ProjectZoneConfiguration : IEntityTypeConfiguration<ProjectZone>
{
    public void Configure(EntityTypeBuilder<ProjectZone> b)
    {
        b.ToTable("zones", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_zones_depth",  "depth BETWEEN 1 AND 5");
            t.HasCheckConstraint("ck_zones_status", "status IN ('active', 'archived')");
            t.HasCheckConstraint(
                "ck_zones_zone_type",
                "zone_type IN ('phase', 'building', 'floor', 'area', 'unit', 'external')");
        });

        b.HasKey(z => z.Id);
        b.Property(z => z.Id).ValueGeneratedNever();

        b.Property(z => z.TenantId)
            .HasConversion<TenantIdValueConverter>()
            .IsRequired();

        b.Property(z => z.ProjectId).IsRequired();
        b.Property(z => z.ParentId);
        b.Property(z => z.Code).IsRequired();
        b.Property(z => z.NameAr);
        b.Property(z => z.NameEn);

        b.Property(z => z.ZoneType)
            .IsRequired()
            .HasConversion(v => v.ToDbValue(), v => ZoneEnumExtensions.ParseZoneType(v));

        b.Property(z => z.Status)
            .IsRequired()
            .HasConversion(v => v.ToDbValue(), v => ZoneEnumExtensions.ParseZoneStatus(v));

        b.Property(z => z.Path).IsRequired();
        b.Property(z => z.Depth).IsRequired();
        b.Property(z => z.SortOrder).IsRequired();
        b.Property(z => z.LevelNo);
        b.Property(z => z.GrossAreaM2).HasPrecision(18, 4);

        b.Property(z => z.CreatedAt).IsRequired();
        b.Property(z => z.UpdatedAt).IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        // FK: (tenant_id, project_id) -> projects(tenant_id, id)
        b.HasOne<Project>()
            .WithMany()
            .HasForeignKey(z => new { z.TenantId, z.ProjectId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // Self-referencing parent
        b.HasOne<ProjectZone>()
            .WithMany()
            .HasForeignKey(z => z.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        // Unique indexes
        b.HasIndex(z => new { z.TenantId, z.Id }).IsUnique();
        b.HasIndex(z => new { z.TenantId, z.ProjectId, z.Code })
            .IsUnique()
            .HasDatabaseName("ux_zones_tenant_project_code");

        // Query indexes
        b.HasIndex(z => new { z.TenantId, z.ProjectId, z.ParentId, z.SortOrder })
            .HasDatabaseName("ix_zones_project_parent_sort");

        b.HasIndex(z => new { z.TenantId, z.ProjectId, z.Path })
            .HasDatabaseName("ix_zones_project_path")
            .HasOperators(null!, null!, "text_pattern_ops");
    }
}
