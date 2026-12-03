using Construction.Core.Core.Domain.Units;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class UnitConversionConfiguration : IEntityTypeConfiguration<UnitConversion>
{
    public void Configure(EntityTypeBuilder<UnitConversion> b)
    {
        b.ToTable("unit_conversions", CoreDbContext.Schema);

        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();

        b.Property(c => c.TenantId)
            .HasConversion<TenantIdValueConverter>()
            .IsRequired();

        b.Property(c => c.FromUnitCode).IsRequired();
        b.Property(c => c.ToUnitCode).IsRequired();
        b.Property(c => c.Factor).HasPrecision(18, 8).IsRequired();
        b.Property(c => c.MaterialId);
        b.Property(c => c.Kind).IsRequired();
        b.Property(c => c.Note);

        b.Property(c => c.CreatedAt).IsRequired();
        b.Property(c => c.UpdatedAt).IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_unit_conversions_factor", "factor > 0");
            t.HasCheckConstraint("ck_unit_conversions_different", "from_unit_code <> to_unit_code");
            t.HasCheckConstraint("ck_unit_conversions_kind", "kind IN ('pack', 'density', 'cross')");
        });

        // Both unit codes must exist for the same tenant.
        b.HasOne<Unit>()
            .WithMany()
            .HasForeignKey(c => new { c.TenantId, c.FromUnitCode })
            .HasPrincipalKey(u => new { u.TenantId, u.Code })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Unit>()
            .WithMany()
            .HasForeignKey(c => new { c.TenantId, c.ToUnitCode })
            .HasPrincipalKey(u => new { u.TenantId, u.Code })
            .OnDelete(DeleteBehavior.Restrict);

        // One row per (tenant, from, to, material). NULLS NOT DISTINCT so a general row
        // (material_id IS NULL) is unique too; the migration creates this index by hand
        // because EF cannot express NULLS NOT DISTINCT.
        b.HasIndex(c => new { c.TenantId, c.FromUnitCode, c.ToUnitCode, c.MaterialId })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasDatabaseName("ux_unit_conversions_pair");

        b.HasIndex(c => c.MaterialId)
            .HasDatabaseName("ix_unit_conversions_material");
    }
}
