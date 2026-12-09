namespace Construction.Docs.Contracts.Dtos;

public sealed record DocumentLinkInput(
    string LinkType,
    string TargetModule,
    Guid TargetId);

public sealed record RegisterDocumentRequest(
    Guid ProjectId,
    string DocumentTypeCode,
    string TitleAr,
    string? TitleEn,
    string? ExternalRef,
    Guid FileId,
    string RevisionLabel,
    DateOnly? IssueDate,
    IReadOnlyList<DocumentLinkInput>? Links = null,
    string? DisciplineCode = null,
    Guid? WorkPackageId = null,
    Guid? PartyId = null,
    DateOnly? ReceivedDate = null);

public sealed record AddDocumentRevisionRequest(
    Guid FileId,
    string RevisionLabel,
    DateOnly? IssueDate,
    string? ChangeNote);

public sealed record RecordDocumentDecisionRequest(
    string DecisionCode,
    string? Note);

public sealed record DocumentListItem(
    Guid Id,
    Guid ProjectId,
    string DocumentTypeCode,
    string TitleAr,
    string? TitleEn,
    string? DisciplineCode,
    Guid? WorkPackageId,
    Guid? PartyId,
    string? ExternalRef,
    string Status,
    int? CurrentRevisionNo,
    string? CurrentRevisionLabel,
    DateTime UpdatedAt);

public sealed record DocumentRevisionDto(
    Guid Id,
    int RevisionNo,
    string RevisionLabel,
    Guid FileId,
    string? ContentSha256,
    string Status,
    bool IsCurrent,
    DateOnly? IssueDate,
    DateOnly ReceivedDate,
    string? ChangeNote,
    string? DecisionCode,
    string? DecisionNote,
    DateTime? DecidedAt,
    Guid? DecidedBy,
    IReadOnlyList<string>? Warnings = null);

public sealed record DocumentLinkDto(
    Guid Id,
    string LinkType,
    string TargetModule,
    Guid TargetId);

public sealed record DocumentDetail(
    Guid Id,
    Guid ProjectId,
    string DocumentTypeCode,
    string TitleAr,
    string? TitleEn,
    string? DisciplineCode,
    Guid? WorkPackageId,
    Guid? PartyId,
    string? ExternalRef,
    string Status,
    Guid? CurrentRevisionId,
    IReadOnlyList<DocumentRevisionDto> Revisions,
    IReadOnlyList<DocumentLinkDto> Links,
    IReadOnlyList<string> Warnings);
