using Construction.Core.Core.Domain.Units;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class UnitConfiguration : IEntityTypeConfiguration<Unit>
{
    public void Configure(EntityTypeBuilder<Unit> b)
    {
        b.ToTable("units", CoreDbContext.Schema);

        b.HasKey(u => u.Id);
        b.Property(x => x.Source).HasDefaultValue("ui").IsRequired();
        b.Property(x => x.ImportBatchId);
        b.Property(u => u.Id).ValueGeneratedNever();

        b.Property(u => u.TenantId)
            .HasConversion<TenantIdValueConverter>()
            .IsRequired();

        b.Property(u => u.Code).IsRequired();
        b.Property(u => u.NameAr).IsRequired();
        b.Property(u => u.NameEn).IsRequired();
        b.Property(u => u.SymbolAr);
        b.Property(u => u.SymbolEn);
        b.Property(u => u.Dimension).IsRequired();
        b.Property(u => u.BaseUnitCode);
        b.Property(u => u.ToBaseFactor).HasPrecision(18, 8);
        b.Property(u => u.QuantityDecimals).IsRequired();
        b.Property(u => u.IsSystem).IsRequired();
        b.Property(u => u.IsActive).IsRequired();
        b.Property(u => u.SortOrder).IsRequired();

        b.Property(u => u.CreatedAt).IsRequired();
        b.Property(u => u.UpdatedAt).IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        var dimensionValues = "'length','area','volume','mass','count','time','lump','power','other'";

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_units_dimension", $"dimension IN ({dimensionValues})");
            t.HasCheckConstraint("ck_units_to_base_factor", "to_base_factor IS NULL OR to_base_factor > 0");
            t.HasCheckConstraint("ck_units_quantity_decimals", "quantity_decimals >= 0");
            // A unit that points at a base unit must carry the multiplier that gets it there.
            t.HasCheckConstraint(
                "ck_units_base_unit_requires_factor",
                "base_unit_code IS NULL OR to_base_factor IS NOT NULL");
        });

        // Self-referencing base unit inside the same tenant: (tenant_id, base_unit_code) -> (tenant_id, code)
        b.HasOne<Unit>()
            .WithMany()
            .HasForeignKey(u => new { u.TenantId, u.BaseUnitCode })
            .HasPrincipalKey(u => new { u.TenantId, u.Code })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(u => new { u.TenantId, u.Id }).IsUnique();
        // (tenant_id, code) uniqueness is enforced by the alternate key ak_units_tenant_id_code,
        // which the base-unit foreign key also needs; no second unique index is created.
        b.HasIndex(u => new { u.TenantId, u.Dimension, u.SortOrder })
            .HasDatabaseName("ix_units_tenant_dimension_sort");
    }
}
