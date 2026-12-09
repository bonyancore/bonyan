using Construction.Docs.Core.Domain.Documents;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Docs.Infrastructure.Persistence.Configurations;

internal sealed class DocumentRevisionConfiguration : IEntityTypeConfiguration<DocumentRevision>
{
    public void Configure(EntityTypeBuilder<DocumentRevision> b)
    {
        b.ToTable("document_revisions", DocsDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_document_revisions_status", "status IN ('uploaded','approved','approved_with_comments','rejected','superseded')");
            table.HasCheckConstraint("ck_document_revisions_no_positive", "revision_no >= 1");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.RevisionLabel).HasMaxLength(100).IsRequired();
        b.Property(x => x.ContentSha256).HasMaxLength(128);
        b.Property(x => x.Status).HasMaxLength(32).IsRequired();
        b.Property(x => x.ChangeNote).HasMaxLength(4000);
        b.Property(x => x.DecisionCode).HasMaxLength(1);
        b.Property(x => x.DecisionNote).HasMaxLength(4000);
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.DocumentId, x.RevisionNo }).IsUnique()
            .HasDatabaseName("ux_document_revisions_number");
        b.HasIndex(x => new { x.TenantId, x.DocumentId, x.RevisionLabel }).IsUnique()
            .HasDatabaseName("ux_document_revisions_label");
        b.HasIndex(x => new { x.TenantId, x.DocumentId, x.FileId }).IsUnique()
            .HasDatabaseName("ux_document_revisions_file");
    }
}
