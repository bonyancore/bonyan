using Construction.Docs.Core.Domain.Documents;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Docs.Infrastructure.Persistence.Configurations;

internal sealed class DocumentLinkConfiguration : IEntityTypeConfiguration<DocumentLink>
{
    public void Configure(EntityTypeBuilder<DocumentLink> b)
    {
        b.ToTable("document_links", DocsDbContext.Schema);
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.LinkType).HasMaxLength(50).IsRequired();
        b.Property(x => x.TargetModule).HasMaxLength(50).IsRequired();
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.HasIndex(x => new { x.TenantId, x.DocumentId, x.LinkType, x.TargetModule, x.TargetId })
            .IsUnique().HasDatabaseName("ux_document_links_target");
    }
}
