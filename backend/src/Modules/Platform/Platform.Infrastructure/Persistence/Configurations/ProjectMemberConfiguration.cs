using Construction.Platform.Core.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// EF Core mapping for <c>platform.project_members</c> (Spec 01 §4.3, PLT-108).
/// </summary>
public sealed class ProjectMemberConfiguration : IEntityTypeConfiguration<ProjectMember>
{
    public void Configure(EntityTypeBuilder<ProjectMember> builder)
    {
        builder.ToTable("project_members", PlatformDbContext.Schema);

        builder.HasKey(pm => pm.Id);
        builder.Property(pm => pm.Id).ValueGeneratedNever();

        builder.Property(pm => pm.TenantId).IsRequired();
        builder.Property(pm => pm.ProjectId).IsRequired();
        builder.Property(pm => pm.UserId).IsRequired();

        builder.Property(pm => pm.RoleCodes)
            .IsRequired()
            .HasColumnType("text[]")
            .HasDefaultValueSql("'{}'::text[]");

        builder.Property(pm => pm.LimitsJson)
            .HasColumnName("limits")
            .IsRequired()
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'{}'::jsonb");

        builder.Property(pm => pm.CanSeeCosts);
        builder.Property(pm => pm.AddedBy).IsRequired();
        builder.Property(pm => pm.AddedAt).IsRequired();
        builder.Property(pm => pm.EndedOn).HasColumnType("date");

        builder.Property(pm => pm.RowVersion)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .IsRowVersion();

        builder.Property(pm => pm.CreatedAt).IsRequired();
        builder.Property(pm => pm.UpdatedAt).IsRequired();

        builder.HasIndex(pm => new { pm.TenantId, pm.ProjectId, pm.UserId })
            .IsUnique()
            .HasDatabaseName("uq_project_members_tenant_project_user");

        // Hottest query in the system (Spec 01 §4.3): visible-projects lookup for active memberships
        builder.HasIndex(pm => new { pm.TenantId, pm.UserId })
            .HasFilter("ended_on IS NULL")
            .HasDatabaseName("ix_project_members_tenant_user_active");

        builder.HasIndex(pm => new { pm.TenantId, pm.UserId, pm.EndedOn })
            .HasDatabaseName("ix_project_members_tenant_user_ended");

        builder.HasIndex(pm => new { pm.TenantId, pm.ProjectId })
            .HasDatabaseName("ix_project_members_project_id");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(pm => new { pm.TenantId, pm.UserId })
            .HasPrincipalKey(u => new { u.TenantId, u.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(pm => new { pm.TenantId, pm.AddedBy })
            .HasPrincipalKey(u => new { u.TenantId, u.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
