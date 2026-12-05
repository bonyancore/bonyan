namespace Construction.Core.Contracts.Dtos;

public sealed record CreatePartyRequest(
    string PartyKind, string CountryCode, string? NameAr = null, string? NameEn = null,
    string? LegalName = null, string? City = null, string? Governorate = null, string? Address = null,
    string? Website = null, string? DefaultCurrency = null, int? PaymentTermsDays = null,
    decimal? CreditLimitAmount = null, string? Notes = null, string InitialStatus = "pending_review",
    IReadOnlyList<string>? Roles = null, IReadOnlyList<CreatePartyIdentifierRequest>? Identifiers = null,
    IReadOnlyList<AddPartyContactRequest>? Contacts = null);
public sealed record UpdatePartyRequest(string? NameAr = null, string? NameEn = null, string? LegalName = null,
    string? CountryCode = null, string? City = null, string? Governorate = null, string? Address = null,
    string? Website = null, string? DefaultCurrency = null, int? PaymentTermsDays = null,
    decimal? CreditLimitAmount = null, string? Notes = null);
public sealed record PartyReasonRequest(string Reason);
public sealed record BlockPartyRequest(string Scope, string ReasonCode);
public sealed record AddPartyRoleRequest(string Role);
public sealed record CreatePartyIdentifierRequest(string IdType, string Value, string? IssuedBy = null, DateTime? ValidTo = null, Guid? FileId = null);
public sealed record UpdatePartyIdentifierRequest(string IdType, string Value, string? IssuedBy = null, DateTime? ValidTo = null, Guid? FileId = null);
public sealed record AddPartyContactRequest(string FullName, string? JobTitle, string ContactType, string? Email, string? Phone, string? WhatsappPhone, string Language = "en", bool IsPrimary = false);
public sealed record UpdatePartyContactRequest(string FullName, string? JobTitle, string ContactType, string? Email, string? Phone, string? WhatsappPhone, string Language = "en", bool IsPrimary = false);
public sealed record PartyRoleSummary(Guid Id, string Role, string QualificationStatus, DateTime? QualifiedUntil);
public sealed record PartyIdentifierSummary(Guid Id, string IdType, string Value, string? IssuedBy, DateTime? ValidTo, Guid? FileId);
public sealed record PartyContactSummary(Guid Id, string FullName, string? JobTitle, string ContactType, string? Email, string? Phone, string? WhatsappPhone, string Language, bool IsPrimary, bool IsActive);
public sealed record PartyDetail(Guid Id, string PartyNo, string PartyKind, string? NameAr, string? NameEn, string? LegalName,
    string NormalizedName, string Status, Guid? MergedIntoId, string CountryCode, string? City, string? Governorate,
    string? Address, string? Website, string? DefaultCurrency, int? PaymentTermsDays, decimal? CreditLimitAmount,
    string? BlockScope, string? BlockReasonCode, DateTime? BlockedAt, Guid? BlockedBy, decimal? RatingScore,
    DateTime? RatingAsOf, string? Notes, IReadOnlyList<PartyRoleSummary> Roles,
    IReadOnlyList<PartyIdentifierSummary> Identifiers, IReadOnlyList<PartyContactSummary> Contacts, uint RowVersion);
public sealed record PartySummary(Guid Id, string PartyNo, string PartyKind, string? NameAr, string? NameEn, string Status, uint RowVersion)
{
    /// <summary>
    /// Non-blocking duplicate warning returned by create. Present when name-similarity detection
    /// found parties that may already be this one; the party was still created. Null when nothing
    /// similar was found, so a clean create stays a clean response.
    /// </summary>
    public IReadOnlyList<PartyDuplicateWarning>? DuplicateWarnings { get; init; }
}

/// <summary>A party that looks like the one just created, for the user to review or merge.</summary>
public sealed record PartyDuplicateWarning(
    Guid CandidateId, Guid OtherPartyId, string OtherPartyNo, string? OtherPartyName,
    decimal Score, string ReasonCodes);
public sealed record PartyDirectoryItem(Guid Id, string PartyNo, string? NameAr, string? NameEn, string Status);
public sealed record PartySearchRequest(string? Query = null, string? Role = null);

// ---- Bank accounts (Phase B) ----

public sealed record AddPartyBankAccountRequest(
    string BankName, string AccountName, string Iban, string Currency,
    string? BranchName = null, Guid? EvidenceFileId = null);

public sealed record RejectPartyBankAccountRequest(string Reason);

public sealed record SupersedePartyBankAccountRequest(Guid ReplacementAccountId);

/// <summary>Bank account as returned to clients. The IBAN is always masked; the ciphertext never leaves the server.</summary>
public sealed record PartyBankAccountSummary(
    Guid Id, string BankName, string? BranchName, string AccountName, string Currency,
    string MaskedIban, string Status, Guid? EvidenceFileId,
    DateTime? VerifiedAt, Guid? VerifiedBy, string? RejectionReason,
    Guid? SupersededByAccountId);

// ---- Duplicates and merge (Phase C) ----

public sealed record PartyDuplicateCandidateSummary(
    Guid Id, Guid PrimaryPartyId, Guid CandidatePartyId, decimal Score,
    string ReasonCodes, string Status, Guid? ReviewedBy, DateTime? ReviewedAt, DateTime CreatedAt);

public sealed record ReviewPartyDuplicateRequest(string Decision);

public sealed record MergePartyRequest(Guid TargetPartyId, string Reason);

public sealed record PartyMergeResult(
    Guid SourcePartyId, Guid TargetPartyId, int ReassignedProjectCount,
    int ReassignedBankAccountCount, DateTime MergedAt);

/// <summary>Outcome of a name-similarity duplicate scan.</summary>
public sealed record PartyDuplicateScanResult(
    int PairsExamined, int CandidatesCreated, IReadOnlyList<PartyDuplicateCandidateSummary> Created);

/// <summary>One row of the append-only merge audit trail.</summary>
public sealed record PartyMergeLogEntry(
    Guid Id, Guid SourcePartyId, Guid TargetPartyId,
    string SourcePartyNo, string TargetPartyNo, string Reason,
    int ReassignedProjectCount, int ReassignedBankAccountCount,
    int DismissedDuplicateCandidateCount,
    Guid MergedBy, DateTime MergedAt);
