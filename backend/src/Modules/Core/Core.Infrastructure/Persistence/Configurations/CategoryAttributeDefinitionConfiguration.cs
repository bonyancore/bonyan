using Construction.Core.Core.Domain.Materials;
using Construction.Core.Core.Domain.Units;
using System.Text.Json;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class CategoryAttributeDefinitionConfiguration : IEntityTypeConfiguration<CategoryAttributeDefinition>
{
    public void Configure(EntityTypeBuilder<CategoryAttributeDefinition> b)
    {
        b.ToTable("material_category_attributes", CoreDbContext.Schema);

        b.HasKey(a => a.Id);
        b.Property(a => a.Id).ValueGeneratedNever();

        b.Property(a => a.TenantId)
            .HasConversion<TenantIdValueConverter>()
            .IsRequired();

        b.Property(a => a.CategoryId).IsRequired();
        b.Property(a => a.AttrKey).IsRequired();
        b.Property(a => a.NameAr).IsRequired();
        b.Property(a => a.NameEn).IsRequired();
        b.Property(a => a.DataType)
            .HasConversion(v => v.ToDbValue(), v => MaterialEnumExtensions.ParseAttributeDataType(v))
            .IsRequired();
        b.Property(a => a.UnitCode);
        b.Property(a => a.EnumValues)
            .HasConversion(v => v!.RootElement.GetRawText(), v => JsonDocument.Parse(v, default))
            .HasColumnType("jsonb");
        b.Property(a => a.IsRequired).IsRequired();
        b.Property(a => a.IsMatchingKey).IsRequired();
        b.Property(a => a.SortOrder).IsRequired();

        b.Property(a => a.CreatedAt).IsRequired();
        b.Property(a => a.UpdatedAt).IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.ToTable(t => t.HasCheckConstraint(
            "ck_material_category_attributes_data_type",
            "data_type IN ('text','number','enum','bool')"));

        b.HasOne<MaterialCategory>()
            .WithMany()
            .HasForeignKey(a => new { a.TenantId, a.CategoryId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Unit>()
            .WithMany()
            .HasForeignKey(a => new { a.TenantId, a.UnitCode })
            .HasPrincipalKey(u => new { u.TenantId, u.Code })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(a => new { a.TenantId, a.CategoryId, a.AttrKey })
            .IsUnique()
            .HasDatabaseName("ux_material_category_attributes_key");
    }
}
