using Construction.Docs.Core.Domain.Documents;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Docs.Infrastructure.Persistence.Configurations;

internal sealed class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> b)
    {
        b.ToTable("documents", DocsDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_documents_status", "status IN ('uploaded','approved','approved_with_comments','rejected','superseded','void')");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.DocumentTypeCode).HasMaxLength(100).IsRequired();
        b.Property(x => x.TitleAr).HasMaxLength(300).IsRequired();
        b.Property(x => x.TitleEn).HasMaxLength(300);
        b.Property(x => x.DisciplineCode).HasMaxLength(100);
        b.Property(x => x.ExternalRef).HasMaxLength(200);
        b.Property(x => x.Status).HasMaxLength(32).IsRequired();
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.Status, x.UpdatedAt });
        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.ExternalRef })
            .IsUnique()
            .HasFilter("external_ref IS NOT NULL")
            .HasDatabaseName("ux_documents_external_ref");
        b.HasMany(x => x.Revisions).WithOne().HasForeignKey(x => new { x.TenantId, x.DocumentId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Links).WithOne().HasForeignKey(x => new { x.TenantId, x.DocumentId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Revisions).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Navigation(x => x.Links).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
