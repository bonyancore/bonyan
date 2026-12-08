using Construction.Core.Core.Domain.Materials;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class MaterialAlternativeConfiguration : IEntityTypeConfiguration<MaterialAlternative>
{
    public void Configure(EntityTypeBuilder<MaterialAlternative> b)
    {
        b.ToTable("material_alternatives", CoreDbContext.Schema, t => t.HasCheckConstraint(
            "ck_material_alternatives_order", "material_id < alternative_material_id"));

        b.HasKey(a => a.Id);
        b.Property(a => a.Id).ValueGeneratedNever();
        b.Property(a => a.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(a => a.Note);
        b.Property(a => a.CreatedAt).IsRequired();
        b.Property(a => a.UpdatedAt).IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.HasOne<Material>()
            .WithMany()
            .HasForeignKey(a => new { a.TenantId, a.MaterialId })
            .HasPrincipalKey(m => new { m.TenantId, m.Id })
            .OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Material>()
            .WithMany()
            .HasForeignKey(a => new { a.TenantId, a.AlternativeMaterialId })
            .HasPrincipalKey(m => new { m.TenantId, m.Id })
            .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(a => new { a.TenantId, a.MaterialId, a.AlternativeMaterialId })
            .IsUnique()
            .HasDatabaseName("ux_material_alternatives_pair");
    }
}
