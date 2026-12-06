using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Platform.Infrastructure.Persistence.Configurations;

public sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("permissions", PlatformDbContext.Schema, t =>
        {
            // Codes are dotted lowercase segments. Three segments is the common shape (module.resource.action);
            // sensitive permissions add a qualifier segment (e.g. core.party.unblock.owner_executive), so the
            // constraint allows one or more trailing segments rather than exactly three.
            t.HasCheckConstraint("ck_permissions_code_format", "code ~ '^[a-z_]+\\.[a-z_]+\\.[a-z_]+(\\.[a-z_]+)*$'");
            t.HasCheckConstraint("ck_permissions_min_plan", "min_plan IN ('starter', 'growth', 'enterprise')");
            t.HasCheckConstraint("ck_permissions_release", "release IN ('R1', 'R2', 'R3')");
        });

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.Property(p => p.Code).IsRequired().HasMaxLength(150);
        builder.HasIndex(p => p.Code).IsUnique().HasDatabaseName("uq_permissions_code");

        builder.Property(p => p.Module).IsRequired().HasMaxLength(64);
        builder.Property(p => p.Resource).IsRequired().HasMaxLength(64);
        builder.Property(p => p.Action).IsRequired().HasMaxLength(64);
        builder.Property(p => p.NameAr).IsRequired().HasMaxLength(200);
        builder.Property(p => p.NameEn).IsRequired().HasMaxLength(200);
        builder.Property(p => p.Description).IsRequired().HasMaxLength(500);
        builder.Property(p => p.IsAmountLimited).IsRequired().HasDefaultValue(false);
        builder.Property(p => p.IsProjectScoped).IsRequired().HasDefaultValue(false);
        builder.Property(p => p.IsSensitive).IsRequired().HasDefaultValue(false);
        builder.Property(p => p.MinPlan).IsRequired().HasMaxLength(32).HasDefaultValue("starter");
        builder.Property(p => p.Release).IsRequired().HasMaxLength(16).HasDefaultValue("R1");
        builder.Property(p => p.DeprecatedAt);
        builder.Property(p => p.CreatedAt).IsRequired();
    }
}

public sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles", PlatformDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_roles_kind", "kind IN ('system', 'custom')");
            t.HasCheckConstraint("ck_roles_audience", "audience IN ('internal', 'external')");
        });

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.TenantId).IsRequired();
        builder.Property(r => r.Code).IsRequired().HasMaxLength(100);
        builder.Property(r => r.NameAr).IsRequired().HasMaxLength(200);
        builder.Property(r => r.NameEn).IsRequired().HasMaxLength(200);
        builder.Property(r => r.Description).HasMaxLength(500);
        builder.Property(r => r.Kind).IsRequired().HasMaxLength(16).HasDefaultValue(Role.KindCustom);
        builder.Property(r => r.Audience).IsRequired().HasMaxLength(16).HasDefaultValue(Role.AudienceInternal);
        builder.Property(r => r.IsAssignable).IsRequired().HasDefaultValue(true);
        builder.Property(r => r.CreatedAt).IsRequired();
        builder.Property(r => r.UpdatedAt).IsRequired();

        builder.HasIndex(r => new { r.TenantId, r.Code })
            .IsUnique()
            .HasDatabaseName("uq_roles_tenant_code");

        builder.HasAlternateKey(r => new { r.TenantId, r.Id })
            .HasName("uq_roles_tenant_id");

        builder.HasIndex(r => new { r.TenantId, r.Kind })
            .HasDatabaseName("ix_roles_tenant_kind");
    }
}

public sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("role_permissions", PlatformDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_role_permissions_field_scope", "field_scope IN ('all', 'own')");
        });

        builder.HasKey(rp => rp.Id);
        builder.Property(rp => rp.Id).ValueGeneratedNever();

        builder.Property(rp => rp.TenantId).IsRequired();
        builder.Property(rp => rp.RoleId).IsRequired();
        builder.Property(rp => rp.PermissionId).IsRequired();

        builder.Property(rp => rp.FieldScope)
            .IsRequired()
            .HasConversion(
                s => s.ToDbValue(),
                v => FieldScopeExtensions.ParseFieldScope(v))
            .HasMaxLength(16)
            .HasDefaultValue(FieldScope.All);

        builder.Property(rp => rp.CreatedAt).IsRequired();

        builder.HasIndex(rp => new { rp.TenantId, rp.RoleId, rp.PermissionId })
            .IsUnique()
            .HasDatabaseName("uq_role_permissions_tenant_role_perm");

        builder.HasIndex(rp => new { rp.TenantId, rp.PermissionId })
            .HasDatabaseName("ix_role_permissions_tenant_perm");

        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(rp => new { rp.TenantId, rp.RoleId })
            .HasPrincipalKey(r => new { r.TenantId, r.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Permission>()
            .WithMany()
            .HasForeignKey(rp => rp.PermissionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class RoleLimitConfiguration : IEntityTypeConfiguration<RoleLimit>
{
    public void Configure(EntityTypeBuilder<RoleLimit> builder)
    {
        builder.ToTable("role_limits", PlatformDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_role_limits_max_amount", "max_amount >= 0");
        });

        builder.HasKey(rl => rl.Id);
        builder.Property(rl => rl.Id).ValueGeneratedNever();

        builder.Property(rl => rl.TenantId).IsRequired();
        builder.Property(rl => rl.RoleId).IsRequired();
        builder.Property(rl => rl.RecordType).IsRequired().HasMaxLength(150);
        builder.Property(rl => rl.MaxAmount).IsRequired().HasColumnType("numeric(18,4)");
        builder.Property(rl => rl.IsUnlimited).IsRequired().HasDefaultValue(false);
        builder.Property(rl => rl.Currency).IsRequired().HasColumnType("char(3)");

        builder.HasIndex(rl => new { rl.TenantId, rl.RoleId, rl.RecordType })
            .IsUnique()
            .HasDatabaseName("uq_role_limits_tenant_role_record");

        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(rl => new { rl.TenantId, rl.RoleId })
            .HasPrincipalKey(r => new { r.TenantId, r.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("user_roles", PlatformDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_user_roles_valid_dates", "valid_to IS NULL OR valid_from IS NULL OR valid_to >= valid_from");
        });

        builder.HasKey(ur => ur.Id);
        builder.Property(ur => ur.Id).ValueGeneratedNever();

        builder.Property(ur => ur.TenantId).IsRequired();
        builder.Property(ur => ur.UserId).IsRequired();
        builder.Property(ur => ur.RoleId).IsRequired();
        builder.Property(ur => ur.ValidFrom);
        builder.Property(ur => ur.ValidTo);
        builder.Property(ur => ur.AssignedAt).IsRequired();
        builder.Property(ur => ur.AssignedBy);

        builder.HasIndex(ur => new { ur.UserId, ur.RoleId })
            .IsUnique()
            .HasDatabaseName("uq_user_roles_user_role");

        builder.HasIndex(ur => new { ur.TenantId, ur.RoleId })
            .HasDatabaseName("ix_user_roles_tenant_role");

        builder.HasIndex(ur => new { ur.TenantId, ur.UserId, ur.ValidFrom, ur.ValidTo })
            .HasDatabaseName("ix_user_roles_tenant_user_active");

        // ON DELETE RESTRICT prevents silently cascading away active, scheduled, or expired assignments
        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(ur => new { ur.TenantId, ur.RoleId })
            .HasPrincipalKey(r => new { r.TenantId, r.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(ur => new { ur.TenantId, ur.UserId })
            .HasPrincipalKey(u => new { u.TenantId, u.Id })
            .OnDelete(DeleteBehavior.Cascade);

        // Composite FK under PostgreSQL MATCH SIMPLE: allows AssignedBy = NULL while enforcing same-tenant when non-NULL
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(ur => new { ur.TenantId, ur.AssignedBy })
            .HasPrincipalKey(u => new { u.TenantId, u.Id })
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);
    }
}
