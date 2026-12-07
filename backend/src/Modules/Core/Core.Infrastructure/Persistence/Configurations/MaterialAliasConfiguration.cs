using Construction.Core.Core.Domain.Materials;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class MaterialAliasConfiguration : IEntityTypeConfiguration<MaterialAlias>
{
    public void Configure(EntityTypeBuilder<MaterialAlias> b)
    {
        b.ToTable("material_aliases", CoreDbContext.Schema);

        b.HasKey(a => a.Id);
        b.Property(a => a.Id).ValueGeneratedNever();

        b.Property(a => a.TenantId)
            .HasConversion<TenantIdValueConverter>()
            .IsRequired();

        b.Property(a => a.MaterialId).IsRequired();
        b.Property(a => a.AliasText).IsRequired();
        b.Property(a => a.NormalizedAlias).IsRequired();
        b.Property(a => a.SupplierPartyId);
        b.Property(a => a.Language).HasDefaultValue("mixed").IsRequired();
        b.Property(a => a.AliasKind).HasDefaultValue("synonym").IsRequired();

        b.Property(a => a.CreatedAt).IsRequired();
        b.Property(a => a.UpdatedAt).IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.HasOne<Material>()
            .WithMany()
            .HasForeignKey(a => new { a.TenantId, a.MaterialId })
            .HasPrincipalKey(m => new { m.TenantId, m.Id })
            .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(a => a.MaterialId).HasDatabaseName("ix_material_aliases_material");
        // ux_material_aliases_normalized (tenant_id, normalized_alias, coalesce(supplier_party_id, zero-uuid))
        // is an expression index and is created by hand in the AddMaterials migration.
    }
}
