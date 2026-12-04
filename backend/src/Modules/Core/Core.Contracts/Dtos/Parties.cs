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
public sealed record PartySummary(Guid Id, string PartyNo, string PartyKind, string? NameAr, string? NameEn, string Status, uint RowVersion);
public sealed record PartyDirectoryItem(Guid Id, string PartyNo, string? NameAr, string? NameEn, string Status);
public sealed record PartySearchRequest(string? Query = null, string? Role = null);
