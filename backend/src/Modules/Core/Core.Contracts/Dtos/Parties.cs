namespace Construction.Core.Contracts.Dtos;

public sealed record CreatePartyRequest(
    string PartyKind, string CountryCode,
    string? NameAr = null, string? NameEn = null, string? LegalName = null,
    List<string>? Roles = null,
    List<CreateIdentifierRequest>? Identifiers = null,
    List<CreateContactRequest>? Contacts = null,
    string? City = null, string? Governorate = null, string? Address = null,
    string? Website = null, string? DefaultCurrency = null,
    int? PaymentTermsDays = null, string? Notes = null);

public sealed record CreateIdentifierRequest(
    string IdType, string Value,
    string? IssuedBy = null, DateOnly? ValidTo = null);

public sealed record CreateContactRequest(
    string FullName, string ContactType, bool IsPrimary,
    string? JobTitle = null, string? Email = null,
    string? Phone = null, string Language = "ar");

public sealed record UpdatePartyRequest(
    string? NameAr = null, string? NameEn = null, string? LegalName = null,
    string? City = null, string? Governorate = null, string? Address = null,
    string? Website = null, string? DefaultCurrency = null,
    int? PaymentTermsDays = null, decimal? CreditLimitAmount = null,
    string? Notes = null);

public sealed record BlockPartyRequest(string Scope, string ReasonCode, string? Reason = null);

/// <summary>Asks someone who may block parties to do so; the party stays active.</summary>
public sealed record RequestPartyBlockRequest(string Reason, string? ReasonCode = null, string? Scope = null);

public sealed record SetPartyTradeScopesRequest(IReadOnlyList<Guid> TradeIds);

public sealed record PartyScopesResponse(Guid PartyId, IReadOnlyList<Guid> TradeIds);

public sealed record PartyBlockHistoryEntry(
    Guid Id, string Action, string? Scope, string? ReasonCode, string? ReasonText, Guid ActorId, DateTimeOffset At);

public sealed record UnblockPartyRequest(string Reason);

public sealed record RejectPartyRequest(string Reason);

public sealed record PartySummary(
    Guid Id, string PartyNo, string? NameAr, string? NameEn,
    string PartyKind, string Status, string CountryCode,
    string? City, string? Governorate, decimal? RatingScore,
    List<PartyRoleSummary> Roles, uint RowVersion);

public sealed record PartyRoleSummary(
    Guid Id, string Role, string QualificationStatus, DateOnly? QualifiedUntil);

public sealed record PartyDetail(
    Guid Id, string PartyNo, string? NameAr, string? NameEn, string? LegalName,
    string PartyKind, string Status, string CountryCode,
    string? City, string? Governorate, string? Address, string? Website,
    string? DefaultCurrency, int? PaymentTermsDays,
    string? BlockScope, string? BlockReasonCode,
    decimal? RatingScore, string? Notes, uint RowVersion,
    List<PartyRoleSummary> Roles,
    List<IdentifierSummary> Identifiers,
    List<ContactSummary> Contacts);

public sealed record IdentifierSummary(
    Guid Id, string IdType, string Value, string? IssuedBy, DateOnly? ValidTo);

public sealed record ContactSummary(
    Guid Id, string FullName, string? JobTitle, string ContactType,
    string? Email, string? Phone, string Language, bool IsPrimary, bool IsActive);

// ---- Endpoints that the plan lists but whose bodies the plan does not define (§6 هـ) ----

public sealed record AddRoleRequest(string Role);

public sealed record UpdateIdentifierRequest(
    string? IdType = null, string? Value = null,
    string? IssuedBy = null, DateOnly? ValidTo = null);

public sealed record UpdateContactRequest(
    string? FullName = null, string? ContactType = null, string? JobTitle = null,
    string? Email = null, string? Phone = null, string? WhatsappPhone = null,
    string? Language = null);

// ---- 107-B: bank accounts ----

public sealed record CreateBankAccountRequest(
    string BankName, string AccountName, string Currency,
    Guid? BankPartyId = null, string? Branch = null,
    string? AccountNo = null, string? Iban = null,
    string? Swift = null, bool IsPrimary = false,
    // A bank account is never edited in place (BR-COR-26): a change is a new row that points at the old one.
    Guid? ReplacesId = null);

public sealed record VerifyBankAccountRequest(
    string VerificationMethod, Guid? EvidenceFileId = null);

public sealed record RejectBankAccountRequest(string Reason);

public sealed record BankAccountSummary(
    Guid Id, string BankName, string AccountName, string Currency,
    string? MaskedAccountNo, string? Iban, string? Swift,
    bool IsPrimary, string Status, Guid? ReplacesId,
    // Soft warnings (BR-COR-27 account name vs legal name; deactivating the last verified account).
    // They never block the operation.
    List<string>? Warnings = null);

// ---- 107-C: duplicates + merge ----

public sealed record MergePartyRequest(Guid KeepPartyId, string Reason);

public sealed record UndoMergeRequest(string Reason);

public sealed record DuplicateCandidateSummary(
    Guid Id, Guid PartyAId, Guid PartyBId,
    string MatchType, decimal Score, string Status);

public sealed record MergeLogSummary(
    Guid Id, string EntityType, Guid FromId, Guid ToId, Guid MergedBy,
    DateTimeOffset MergedAt, string Reason, string RepointedCounts, DateTimeOffset UndoUntil);
