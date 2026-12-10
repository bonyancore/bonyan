using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Platform.Infrastructure.Persistence.Configurations;

internal static class EntitlementEnumConversions
{
    public static string ToDbValue(this ModuleKind kind) => kind switch
    {
        ModuleKind.Foundation => "foundation",
        ModuleKind.Module => "module",
        ModuleKind.Addon => "addon",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    public static ModuleKind ParseModuleKind(string value) => value switch
    {
        "foundation" => ModuleKind.Foundation,
        "module" => ModuleKind.Module,
        "addon" => ModuleKind.Addon,
        _ => throw new InvalidOperationException($"Unknown module kind '{value}'.")
    };

    public static string ToDbValue(this EntitlementSource source) => source switch
    {
        EntitlementSource.Plan => "plan",
        EntitlementSource.Addon => "addon",
        EntitlementSource.Trial => "trial",
        EntitlementSource.Promo => "promo",
        EntitlementSource.Manual => "manual",
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null)
    };

    public static EntitlementSource ParseEntitlementSource(string value) => value switch
    {
        "plan" => EntitlementSource.Plan,
        "addon" => EntitlementSource.Addon,
        "trial" => EntitlementSource.Trial,
        "promo" => EntitlementSource.Promo,
        "manual" => EntitlementSource.Manual,
        _ => throw new InvalidOperationException($"Unknown entitlement source '{value}'.")
    };

    public static string ToDbValue(this EntitlementStatus status) => status switch
    {
        EntitlementStatus.Trial => "trial",
        EntitlementStatus.Active => "active",
        EntitlementStatus.ReadOnly => "read_only",
        EntitlementStatus.Suspended => "suspended",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };

    public static EntitlementStatus ParseEntitlementStatus(string value) => value switch
    {
        "trial" => EntitlementStatus.Trial,
        "active" => EntitlementStatus.Active,
        "read_only" => EntitlementStatus.ReadOnly,
        "suspended" => EntitlementStatus.Suspended,
        _ => throw new InvalidOperationException($"Unknown entitlement status '{value}'.")
    };
}

public sealed class SectionCatalogItemConfiguration : IEntityTypeConfiguration<SectionCatalogItem>
{
    public void Configure(EntityTypeBuilder<SectionCatalogItem> builder)
    {
        builder.ToTable("section_catalog", PlatformDbContext.Schema);

        builder.HasKey(x => x.Code);
        builder.Property(x => x.Code).HasMaxLength(64).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.NameEn).HasMaxLength(200).IsRequired();
        builder.Property(x => x.SortOrder).IsRequired();

        builder.HasIndex(x => x.SortOrder)
            .HasDatabaseName("ix_section_catalog_sort_order");
    }
}

public sealed class ModuleCatalogItemConfiguration : IEntityTypeConfiguration<ModuleCatalogItem>
{
    public void Configure(EntityTypeBuilder<ModuleCatalogItem> builder)
    {
        builder.ToTable("module_catalog", PlatformDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_module_catalog_kind", "kind IN ('foundation', 'module', 'addon')");
        });

        builder.HasKey(x => x.Code);
        builder.Property(x => x.Code).HasMaxLength(64).IsRequired();
        builder.Property(x => x.SectionCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.NameEn).HasMaxLength(200).IsRequired();

        builder.Property(x => x.Kind)
            .HasMaxLength(32)
            .IsRequired()
            .HasConversion(
                v => v.ToDbValue(),
                v => EntitlementEnumConversions.ParseModuleKind(v));

        builder.Property(x => x.DependsOn)
            .IsRequired()
            .HasColumnType("text[]")
            .HasDefaultValueSql("'{}'::text[]");

        builder.Property(x => x.Features)
            .IsRequired()
            .HasColumnType("text[]")
            .HasDefaultValueSql("'{}'::text[]");

        builder.Property(x => x.Release).HasMaxLength(16).IsRequired();
        builder.Property(x => x.IsSellable).IsRequired();

        builder.HasIndex(x => x.SectionCode)
            .HasDatabaseName("ix_module_catalog_section_code");

        builder.HasOne<SectionCatalogItem>()
            .WithMany()
            .HasForeignKey(x => x.SectionCode)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PlanModuleDefaultConfiguration : IEntityTypeConfiguration<PlanModuleDefault>
{
    public void Configure(EntityTypeBuilder<PlanModuleDefault> builder)
    {
        builder.ToTable("plan_module_defaults", PlatformDbContext.Schema);

        builder.HasKey(x => new { x.PlanCode, x.ModuleCode });
        builder.Property(x => x.PlanCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ModuleCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Included).IsRequired();

        builder.Property(x => x.LimitsJson)
            .HasColumnName("limits")
            .IsRequired()
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'{}'::jsonb");

        builder.HasOne<PlatformPlan>()
            .WithMany()
            .HasForeignKey(x => x.PlanCode)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ModuleCatalogItem>()
            .WithMany()
            .HasForeignKey(x => x.ModuleCode)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class TenantModuleEntitlementConfiguration : IEntityTypeConfiguration<TenantModuleEntitlement>
{
    public void Configure(EntityTypeBuilder<TenantModuleEntitlement> builder)
    {
        builder.ToTable("tenant_module_entitlements", PlatformDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_tenant_module_entitlements_source", "source IN ('plan', 'addon', 'trial', 'promo', 'manual')");
            t.HasCheckConstraint("ck_tenant_module_entitlements_status", "status IN ('trial', 'active', 'read_only', 'suspended')");
            t.HasCheckConstraint("ck_tenant_module_entitlements_dates", "ends_on IS NULL OR ends_on >= starts_on");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasAlternateKey(x => new { x.TenantId, x.Id })
            .HasName("ak_tenant_module_entitlements_tenant_id_id");
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.ModuleCode).HasMaxLength(64).IsRequired();

        builder.Property(x => x.Source)
            .HasMaxLength(32)
            .IsRequired()
            .HasConversion(
                v => v.ToDbValue(),
                v => EntitlementEnumConversions.ParseEntitlementSource(v));

        builder.Property(x => x.PlanCode).HasMaxLength(32);

        builder.Property(x => x.Status)
            .HasMaxLength(32)
            .IsRequired()
            .HasConversion(
                v => v.ToDbValue(),
                v => EntitlementEnumConversions.ParseEntitlementStatus(v));

        builder.Property(x => x.StartsOn).HasColumnType("date").IsRequired();
        builder.Property(x => x.EndsOn).HasColumnType("date");

        builder.Property(x => x.LimitsOverrideJson)
            .HasColumnName("limits_override")
            .IsRequired()
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'{}'::jsonb");

        builder.Property(x => x.FeaturesAdd)
            .IsRequired()
            .HasColumnType("text[]")
            .HasDefaultValueSql("'{}'::text[]");

        builder.Property(x => x.FeaturesRemove)
            .IsRequired()
            .HasColumnType("text[]")
            .HasDefaultValueSql("'{}'::text[]");

        builder.Property(x => x.ContractRef).HasMaxLength(128);
        builder.Property(x => x.Reason).HasMaxLength(500);

        builder.Property(x => x.RowVersion)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .IsRowVersion();

        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.ModuleCode })
            .IsUnique()
            .HasDatabaseName("uq_tenant_module_entitlements_tenant_module");

        builder.HasIndex(x => new { x.TenantId, x.Status })
            .HasDatabaseName("ix_tenant_module_entitlements_tenant_status");

        builder.HasIndex(x => x.EndsOn)
            .HasFilter("ends_on IS NOT NULL")
            .HasDatabaseName("ix_tenant_module_entitlements_ends_on");

        builder.HasOne<ModuleCatalogItem>()
            .WithMany()
            .HasForeignKey(x => x.ModuleCode)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class EntitlementHistoryEntryConfiguration : IEntityTypeConfiguration<EntitlementHistoryEntry>
{
    public void Configure(EntityTypeBuilder<EntitlementHistoryEntry> builder)
    {
        builder.ToTable("entitlement_history", PlatformDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_entitlement_history_prev_status", "previous_status IS NULL OR previous_status IN ('trial', 'active', 'read_only', 'suspended')");
            t.HasCheckConstraint("ck_entitlement_history_new_status", "new_status IN ('trial', 'active', 'read_only', 'suspended')");
            t.HasCheckConstraint("ck_entitlement_history_source", "source IN ('plan', 'addon', 'trial', 'promo', 'manual')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.EntitlementId).IsRequired();
        builder.Property(x => x.ModuleCode).HasMaxLength(64).IsRequired();

        builder.Property(x => x.PreviousStatus)
            .HasMaxLength(32)
            .HasConversion(
                v => v.HasValue ? v.Value.ToDbValue() : null,
                v => string.IsNullOrWhiteSpace(v) ? null : EntitlementEnumConversions.ParseEntitlementStatus(v));

        builder.Property(x => x.NewStatus)
            .HasMaxLength(32)
            .IsRequired()
            .HasConversion(
                v => v.ToDbValue(),
                v => EntitlementEnumConversions.ParseEntitlementStatus(v));

        builder.Property(x => x.Source)
            .HasMaxLength(32)
            .IsRequired()
            .HasConversion(
                v => v.ToDbValue(),
                v => EntitlementEnumConversions.ParseEntitlementSource(v));

        builder.Property(x => x.PlanCode).HasMaxLength(32);
        builder.Property(x => x.StartsOn).HasColumnType("date").IsRequired();
        builder.Property(x => x.EndsOn).HasColumnType("date");
        builder.Property(x => x.ChangedByOperatorId);
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.At).IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.ModuleCode, x.At })
            .HasDatabaseName("ix_entitlement_history_tenant_module_at");

        builder.HasIndex(x => new { x.TenantId, x.EntitlementId })
            .HasDatabaseName("ix_entitlement_history_tenant_entitlement");

        builder.HasOne<TenantModuleEntitlement>()
            .WithMany()
            .HasForeignKey(x => new { x.TenantId, x.EntitlementId })
            .HasPrincipalKey(e => new { e.TenantId, e.Id })
            .HasConstraintName("fk_entitlement_history_entitlement_tenant_id")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
