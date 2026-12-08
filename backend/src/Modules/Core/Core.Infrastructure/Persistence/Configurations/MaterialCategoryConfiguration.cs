using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.Materials;
using Construction.Core.Core.Domain.Units;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class MaterialCategoryConfiguration : IEntityTypeConfiguration<MaterialCategory>
{
    public void Configure(EntityTypeBuilder<MaterialCategory> b)
    {
        b.ToTable("material_categories", CoreDbContext.Schema);

        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();

        b.Property(c => c.TenantId)
            .HasConversion<TenantIdValueConverter>()
            .IsRequired();

        b.Property(c => c.Code).IsRequired();
        b.Property(c => c.ParentId);
        b.Property(c => c.NameAr).IsRequired();
        b.Property(c => c.NameEn).IsRequired();
        // trade_id has no FK yet: the trades table arrives with COR-109.
        b.Property(c => c.TradeId);
        b.Property(c => c.DefaultCostCodeId);
        b.Property(c => c.DefaultUnitCode);
        b.Property(c => c.ValidityDays).IsRequired();
        b.Property(c => c.VolatilityClass)
            .HasConversion(v => v.ToDbValue(), v => MaterialEnumExtensions.ParseVolatilityClass(v))
            .IsRequired();
        b.Property(c => c.SortOrder).IsRequired();
        b.Property(c => c.SeedKey);
        b.Property(c => c.IsCustomized).IsRequired();
        b.Property(c => c.IsActive).IsRequired();

        b.Property(c => c.CreatedAt).IsRequired();
        b.Property(c => c.UpdatedAt).IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_material_categories_validity_days", "validity_days >= 1");
            t.HasCheckConstraint(
                "ck_material_categories_volatility_class",
                "volatility_class IN ('high','medium','low')");
        });

        b.HasOne<MaterialCategory>()
            .WithMany()
            .HasForeignKey(c => new { c.TenantId, c.ParentId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<CostCode>()
            .WithMany()
            .HasForeignKey(c => new { c.TenantId, c.DefaultCostCodeId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Unit>()
            .WithMany()
            .HasForeignKey(c => new { c.TenantId, c.DefaultUnitCode })
            .HasPrincipalKey(u => new { u.TenantId, u.Code })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(c => new { c.TenantId, c.Id }).IsUnique();
        b.HasIndex(c => new { c.TenantId, c.Code })
            .IsUnique()
            .HasDatabaseName("ux_material_categories_tenant_code");
    }
}
