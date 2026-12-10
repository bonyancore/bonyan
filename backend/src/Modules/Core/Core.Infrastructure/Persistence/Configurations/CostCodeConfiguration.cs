using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.Units;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class CostCodeConfiguration : IEntityTypeConfiguration<CostCode>
{
    public void Configure(EntityTypeBuilder<CostCode> b)
    {
        b.ToTable("cost_codes", CoreDbContext.Schema);

        b.HasKey(c => c.Id);
        b.Property(x => x.Source).HasDefaultValue("ui").IsRequired();
        b.Property(x => x.ImportBatchId);
        b.Property(c => c.Id).ValueGeneratedNever();

        b.Property(c => c.TenantId)
            .HasConversion<TenantIdValueConverter>()
            .IsRequired();

        b.Property(c => c.Code).IsRequired();
        b.Property(c => c.ParentId);
        b.Property(c => c.Level).IsRequired();
        b.Property(c => c.Path).IsRequired();
        b.Property(c => c.NameAr).IsRequired();
        b.Property(c => c.NameEn).IsRequired();
        b.Property(c => c.TradeId);
        b.Property(c => c.Category);
        b.Property(c => c.IsPostable).IsRequired();
        b.Property(c => c.DefaultUnitCode);
        b.Property(c => c.IsActive).IsRequired();
        b.Property(c => c.SortOrder).IsRequired();
        b.Property(c => c.SeedKey);
        b.Property(c => c.IsCustomized).IsRequired();

        b.Property(c => c.CreatedAt).IsRequired();
        b.Property(c => c.UpdatedAt).IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        var categoryValues = "'material','labour','subcontract','equipment','other'";

        b.ToTable(t =>
        {
            t.HasCheckConstraint(
                "ck_cost_codes_level",
                $"level BETWEEN {CostCodeHierarchy.MinLevel} AND {CostCodeHierarchy.MaxLevel}");
            t.HasCheckConstraint(
                "ck_cost_codes_category",
                $"category IS NULL OR category IN ({categoryValues})");
            t.HasCheckConstraint(
                "ck_cost_codes_postable_needs_category",
                "NOT (is_postable AND category IS NULL)");
        });

        // Self-referencing parent inside the same tenant.
        b.HasOne<CostCode>()
            .WithMany()
            .HasForeignKey(c => new { c.TenantId, c.ParentId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // default_unit_code -> core.units (tenant_id, code), added by COR-105.
        b.HasOne<Unit>()
            .WithMany()
            .HasForeignKey(c => new { c.TenantId, c.DefaultUnitCode })
            .HasPrincipalKey(u => new { u.TenantId, u.Code })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(c => new { c.TenantId, c.Id }).IsUnique();
        b.HasIndex(c => new { c.TenantId, c.Code })
            .IsUnique()
            .HasDatabaseName("ux_cost_codes_tenant_code");
        b.HasIndex(c => new { c.TenantId, c.ParentId, c.SortOrder })
            .HasDatabaseName("ix_cost_codes_tenant_parent_sort");
        b.HasIndex(c => new { c.TenantId, c.TradeId, c.Category })
            .HasDatabaseName("ix_cost_codes_tenant_trade_category");
        // Path prefix search (subtree queries) uses text_pattern_ops so LIKE 'prefix%'
        // can use the index.
        b.HasIndex(c => new { c.TenantId, c.Path })
            .HasDatabaseName("ix_cost_codes_tenant_path")
            .HasOperators(null!, "text_pattern_ops");        b.HasIndex(c => c.SeedKey)
            .HasDatabaseName("ix_cost_codes_seed_key");
    }
}
