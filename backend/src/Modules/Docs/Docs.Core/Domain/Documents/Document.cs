using Construction.Docs.Contracts;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Docs.Core.Domain.Documents;

public sealed class Document : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private readonly List<DocumentRevision> _revisions = [];
    private readonly List<DocumentLink> _links = [];

    private Document() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public string DocumentTypeCode { get; private set; } = string.Empty;
    public string TitleAr { get; private set; } = string.Empty;
    public string? TitleEn { get; private set; }
    public string? DisciplineCode { get; private set; }
    public Guid? WorkPackageId { get; private set; }
    public Guid? PartyId { get; private set; }
    public string? ExternalRef { get; private set; }
    public string Status { get; private set; } = DocumentStatus.Uploaded;
    public Guid? CurrentRevisionId { get; private set; }
    public IReadOnlyCollection<DocumentRevision> Revisions => _revisions.AsReadOnly();
    public IReadOnlyCollection<DocumentLink> Links => _links.AsReadOnly();
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }

    public static Document Register(
        Guid id,
        TenantId tenantId,
        Guid projectId,
        string documentTypeCode,
        string titleAr,
        string? titleEn,
        string? disciplineCode,
        Guid? workPackageId,
        Guid? partyId,
        string? externalRef,
        Guid revisionId,
        string revisionLabel,
        Guid fileId,
        string? contentSha256,
        DateOnly? issueDate,
        DateOnly receivedDate)
    {
        if (id == Guid.Empty || revisionId == Guid.Empty || projectId == Guid.Empty)
        {
            throw new ArgumentException("Document, revision and project ids are required.");
        }

        if (string.IsNullOrWhiteSpace(documentTypeCode) || documentTypeCode.Length > 100)
        {
            throw new ArgumentException("A document type code of at most 100 characters is required.", nameof(documentTypeCode));
        }

        var normalizedArabicTitle = NormalizeTitle(titleAr, nameof(titleAr));
        var normalizedEnglishTitle = string.IsNullOrWhiteSpace(titleEn) ? null : NormalizeTitle(titleEn, nameof(titleEn));
        if (normalizedArabicTitle is null && normalizedEnglishTitle is null)
        {
            throw new ArgumentException("At least one document title is required.");
        }

        var document = new Document
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = projectId,
            DocumentTypeCode = documentTypeCode.Trim().ToLowerInvariant(),
            TitleAr = normalizedArabicTitle ?? normalizedEnglishTitle!,
            TitleEn = normalizedEnglishTitle,
            DisciplineCode = NormalizeCode(disciplineCode, 100, nameof(disciplineCode)),
            WorkPackageId = workPackageId,
            PartyId = partyId,
            ExternalRef = string.IsNullOrWhiteSpace(externalRef) ? null : externalRef.Trim(),
            Status = DocumentStatus.Uploaded,
            CurrentRevisionId = revisionId
        };
        document._revisions.Add(DocumentRevision.Create(
            revisionId, tenantId, id, 1, revisionLabel, fileId, contentSha256, issueDate, receivedDate, null, true));
        return document;
    }

    public DocumentRevision AddRevision(
        Guid revisionId,
        Guid fileId,
        string revisionLabel,
        string? contentSha256,
        DateOnly? issueDate,
        DateOnly receivedDate,
        string? changeNote)
    {
        EnsureNotVoid();
        if (_revisions.Any(revision => revision.FileId == fileId))
        {
            throw new DomainRuleViolation(DocsErrorCodes.SameFileAsCurrentRevision);
        }

        if (string.IsNullOrWhiteSpace(revisionLabel))
        {
            throw new ArgumentException("A revision label is required.", nameof(revisionLabel));
        }
        var normalizedRevisionLabel = revisionLabel.Trim();
        if (_revisions.Any(revision => string.Equals(revision.RevisionLabel, normalizedRevisionLabel, StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainRuleViolation(DocsErrorCodes.RevisionLabelExists);
        }

        if (_revisions.Count > 0 && string.IsNullOrWhiteSpace(changeNote))
        {
            throw new DomainRuleViolation(DocsErrorCodes.ChangeNoteRequired);
        }

        var hasApprovedCurrent = _revisions.Any(revision =>
            revision.IsCurrent &&
            (revision.Status is DocumentStatus.Approved or DocumentStatus.ApprovedWithComments));
        var previousCurrent = _revisions.SingleOrDefault(revision => revision.IsCurrent);
        var newRevision = DocumentRevision.Create(
            revisionId,
            TenantId,
            Id,
            _revisions.Count + 1,
            revisionLabel,
            fileId,
            contentSha256,
            issueDate,
            receivedDate,
            changeNote,
            isCurrent: !hasApprovedCurrent);

        _revisions.Add(newRevision);
        if (!hasApprovedCurrent)
        {
            if (previousCurrent is not null)
            {
                previousCurrent.Supersede(DateTime.UtcNow);
                newRevision.MarkSupersedes(previousCurrent.Id);
            }
            CurrentRevisionId = newRevision.Id;
            Status = DocumentStatus.Uploaded;
        }

        return newRevision;
    }

    public void Void()
    {
        EnsureNotVoid();
        Status = DocumentStatus.Void;
    }

    public void AddLink(Guid linkId, string linkType, string targetModule, Guid targetId)
    {
        EnsureNotVoid();
        ArgumentNullException.ThrowIfNull(linkType);
        ArgumentNullException.ThrowIfNull(targetModule);
        var normalizedLinkType = linkType.Trim().ToLowerInvariant();
        var normalizedTargetModule = targetModule.Trim().ToLowerInvariant();
        if (_links.Any(link => string.Equals(link.LinkType, normalizedLinkType, StringComparison.Ordinal) &&
                               string.Equals(link.TargetModule, normalizedTargetModule, StringComparison.Ordinal) &&
                               link.TargetId == targetId))
        {
            return;
        }

        _links.Add(DocumentLink.Create(linkId, TenantId, Id, linkType, targetModule, targetId));
    }

    public void RecordDecision(Guid revisionId, string decisionCode, string? note, Guid actorId, DateTime at)
    {
        EnsureNotVoid();
        if (actorId == Guid.Empty)
        {
            throw new ArgumentException("A decision actor is required.", nameof(actorId));
        }

        if (decisionCode is not ("A" or "B" or "C" or "D"))
        {
            throw new DomainRuleViolation(DocsErrorCodes.DecisionInvalid);
        }

        if (decisionCode is "C" or "D" && string.IsNullOrWhiteSpace(note))
        {
            throw new DomainRuleViolation(DocsErrorCodes.DecisionNoteRequired);
        }

        var revision = _revisions.SingleOrDefault(item => item.Id == revisionId)
            ?? throw new DomainRuleViolation(DocsErrorCodes.DocumentNotFound);
        if (revision.Status is DocumentStatus.Approved or DocumentStatus.ApprovedWithComments or
            DocumentStatus.Rejected or DocumentStatus.Superseded)
        {
            throw new DomainRuleViolation(DocsErrorCodes.RevisionDecisionFinal);
        }
        if (decisionCode is "A" or "B")
        {
            var previous = _revisions.SingleOrDefault(item => item.IsCurrent);
            if (previous is not null && previous.Id != revision.Id &&
                (previous.Status is DocumentStatus.Approved or DocumentStatus.ApprovedWithComments))
            {
                previous.Supersede(at);
                revision.MarkSupersedes(previous.Id);
            }

            revision.Approve(decisionCode, note, actorId, at);
            CurrentRevisionId = revision.Id;
            Status = revision.Status;
            return;
        }

        revision.Reject(decisionCode, note, actorId, at);
        if (revision.Id == CurrentRevisionId && _revisions.Any(item => item.IsCurrent && item.Id != revision.Id))
        {
            CurrentRevisionId = _revisions.Single(item => item.IsCurrent && item.Id != revision.Id).Id;
        }

        var current = _revisions.SingleOrDefault(item => item.Id == CurrentRevisionId);
        Status = current?.Status ?? revision.Status;
    }

    private void EnsureNotVoid()
    {
        if (Status == DocumentStatus.Void)
        {
            throw new DomainRuleViolation(DocsErrorCodes.DocumentVoid);
        }
    }

    private static string? NormalizeTitle(string? title, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var value = title.Trim();
        if (value.Length > 300)
        {
            throw new ArgumentException("A document title cannot exceed 300 characters.", parameterName);
        }

        return value;
    }

    private static string? NormalizeCode(string? value, int maxLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim();
        if (normalized.Length > maxLength)
        {
            throw new ArgumentException($"The value cannot exceed {maxLength} characters.", parameterName);
        }
        return normalized.ToLowerInvariant();
    }
}
