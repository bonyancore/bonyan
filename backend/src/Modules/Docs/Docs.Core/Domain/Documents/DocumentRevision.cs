using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Docs.Core.Domain.Documents;

public sealed class DocumentRevision : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private DocumentRevision() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid DocumentId { get; private set; }
    public int RevisionNo { get; private set; }
    public string RevisionLabel { get; private set; } = string.Empty;
    public Guid FileId { get; private set; }
    public string? ContentSha256 { get; private set; }
    public DateOnly? IssueDate { get; private set; }
    public DateOnly ReceivedDate { get; private set; }
    public string Status { get; private set; } = DocumentStatus.Uploaded;
    public bool IsCurrent { get; private set; }
    public Guid? SupersedesRevisionId { get; private set; }
    public DateTime? SupersededAt { get; private set; }
    public string? ChangeNote { get; private set; }
    public string? DecisionCode { get; private set; }
    public string? DecisionNote { get; private set; }
    public DateTime? DecidedAt { get; private set; }
    public Guid? DecidedBy { get; private set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }

    internal static DocumentRevision Create(
        Guid id,
        TenantId tenantId,
        Guid documentId,
        int revisionNo,
        string revisionLabel,
        Guid fileId,
        string? contentSha256,
        DateOnly? issueDate,
        DateOnly receivedDate,
        string? changeNote,
        bool isCurrent)
    {
        if (id == Guid.Empty || documentId == Guid.Empty || fileId == Guid.Empty)
        {
            throw new ArgumentException("Document, revision and file ids are required.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(revisionNo, 1);

        if (string.IsNullOrWhiteSpace(revisionLabel) || revisionLabel.Trim().Length > 100)
        {
            throw new ArgumentException("A revision label of at most 100 characters is required.", nameof(revisionLabel));
        }

        return new DocumentRevision
        {
            Id = id,
            TenantId = tenantId,
            DocumentId = documentId,
            RevisionNo = revisionNo,
            RevisionLabel = revisionLabel.Trim(),
            FileId = fileId,
            ContentSha256 = string.IsNullOrWhiteSpace(contentSha256) ? null : contentSha256.Trim(),
            IssueDate = issueDate,
            ReceivedDate = receivedDate,
            ChangeNote = string.IsNullOrWhiteSpace(changeNote) ? null : changeNote.Trim(),
            Status = DocumentStatus.Uploaded,
            IsCurrent = isCurrent
        };
    }

    internal void Approve(string decisionCode, string? note, Guid actorId, DateTime decidedAt)
    {
        DecisionCode = decisionCode;
        DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        DecidedAt = decidedAt;
        DecidedBy = actorId;
        Status = decisionCode == "B" ? DocumentStatus.ApprovedWithComments : DocumentStatus.Approved;
        IsCurrent = true;
    }

    internal void Reject(string decisionCode, string? note, Guid actorId, DateTime decidedAt)
    {
        DecisionCode = decisionCode;
        DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        DecidedAt = decidedAt;
        DecidedBy = actorId;
        Status = DocumentStatus.Rejected;
        IsCurrent = false;
    }

    internal void Supersede(DateTime at)
    {
        Status = DocumentStatus.Superseded;
        IsCurrent = false;
        SupersededAt = at;
    }

    internal void MarkSupersedes(Guid previousRevisionId) => SupersedesRevisionId = previousRevisionId;
}
