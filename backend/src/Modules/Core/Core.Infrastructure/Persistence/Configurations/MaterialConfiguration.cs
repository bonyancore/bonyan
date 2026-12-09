using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.Materials;
using Construction.Core.Core.Domain.Units;
using System.Text.Json;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class MaterialConfiguration : IEntityTypeConfiguration<Material>
{
    public void Configure(EntityTypeBuilder<Material> b)
    {
        b.ToTable("materials", CoreDbContext.Schema);

        b.HasKey(m => m.Id);
        b.Property(x => x.Source).HasDefaultValue("ui").IsRequired();
        b.Property(x => x.ImportBatchId);
        b.Property(m => m.Id).ValueGeneratedNever();

        b.Property(m => m.TenantId)
            .HasConversion<TenantIdValueConverter>()
            .IsRequired();

        b.Property(m => m.Code).IsRequired();
        b.Property(m => m.CategoryId).IsRequired();
        b.Property(m => m.NameAr).IsRequired();
        b.Property(m => m.NameEn).IsRequired();
        b.Property(m => m.SpecTextAr);
        b.Property(m => m.SpecTextEn);
        b.Property(m => m.StandardRef);
        b.Property(m => m.Specs)
            .HasConversion(v => v.RootElement.GetRawText(), v => JsonDocument.Parse(v, default))
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'{}'::jsonb")
            .IsRequired();
        b.Property(m => m.BaseUnitCode).IsRequired();
        b.Property(m => m.DefaultPurchaseUnitCode);
        // trade_id has no FK yet: the trades table arrives with COR-109.
        b.Property(m => m.TradeId);
        b.Property(m => m.DefaultCostCodeId);
        b.Property(m => m.ValidityDaysOverride);
        b.Property(m => m.SearchText).IsRequired();
        b.Property(m => m.Status)
            .HasConversion(v => v.ToDbValue(), v => MaterialEnumExtensions.ParseMaterialStatus(v))
            .IsRequired();
        b.Property(m => m.MergedIntoId);
        b.Property(m => m.IsStandard).IsRequired();
        b.Property(m => m.SeedKey);
        b.Property(m => m.IsCustomized).IsRequired();

        b.Property(m => m.CreatedAt).IsRequired();
        b.Property(m => m.UpdatedAt).IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.ToTable(t =>
        {
            t.HasCheckConstraint(
                "ck_materials_status",
                "status IN ('active','pending_review','inactive','merged')");
            t.HasCheckConstraint(
                "ck_materials_validity_days_override",
                "validity_days_override IS NULL OR validity_days_override >= 1");
        });

        b.HasOne<MaterialCategory>()
            .WithMany()
            .HasForeignKey(m => new { m.TenantId, m.CategoryId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Material>()
            .WithMany()
            .HasForeignKey(m => new { m.TenantId, m.MergedIntoId })
            .HasPrincipalKey(m => new { m.TenantId, m.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Unit>()
            .WithMany()
            .HasForeignKey(m => new { m.TenantId, m.BaseUnitCode })
            .HasPrincipalKey(u => new { u.TenantId, u.Code })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<Unit>()
            .WithMany()
            .HasForeignKey(m => new { m.TenantId, m.DefaultPurchaseUnitCode })
            .HasPrincipalKey(u => new { u.TenantId, u.Code })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<CostCode>()
            .WithMany()
            .HasForeignKey(m => new { m.TenantId, m.DefaultCostCodeId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(m => new { m.TenantId, m.Id }).IsUnique();
        b.HasIndex(m => new { m.TenantId, m.Code })
            .IsUnique()
            .HasDatabaseName("ux_materials_tenant_code");
        b.HasIndex(m => new { m.CategoryId, m.Status })
            .HasDatabaseName("ix_materials_category_status");
        b.HasIndex(m => m.MergedIntoId)
            .HasDatabaseName("ix_materials_merged_into");
        // GIN trigram index on search_text is created by hand in the AddMaterials migration.
    }
}
