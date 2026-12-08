using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Docs.Core.Domain.Documents;

public sealed class DocumentLink : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private DocumentLink() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid DocumentId { get; private set; }
    public string LinkType { get; private set; } = string.Empty;
    public string TargetModule { get; private set; } = string.Empty;
    public Guid TargetId { get; private set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }

    internal static DocumentLink Create(
        Guid id,
        TenantId tenantId,
        Guid documentId,
        string linkType,
        string targetModule,
        Guid targetId)
    {
        if (id == Guid.Empty || documentId == Guid.Empty || targetId == Guid.Empty)
        {
            throw new ArgumentException("Document link ids are required.");
        }

        if (string.IsNullOrWhiteSpace(linkType) || linkType.Length > 50)
        {
            throw new ArgumentException("A link type of at most 50 characters is required.", nameof(linkType));
        }

        if (string.IsNullOrWhiteSpace(targetModule) || targetModule.Length > 50)
        {
            throw new ArgumentException("A target module of at most 50 characters is required.", nameof(targetModule));
        }

        return new DocumentLink
        {
            Id = id,
            TenantId = tenantId,
            DocumentId = documentId,
            LinkType = linkType.Trim().ToLowerInvariant(),
            TargetModule = targetModule.Trim().ToLowerInvariant(),
            TargetId = targetId
        };
    }
}
