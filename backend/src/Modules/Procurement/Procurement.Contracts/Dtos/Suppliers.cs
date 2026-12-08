namespace Construction.Procurement.Contracts;

public sealed record SupplierProfileSummary(
    Guid PartyId,
    string PartyNo,
    string? NameAr,
    string? NameEn,
    string PartyStatus,
    string Status);

public sealed record SupplierProfileDetails(
    Guid PartyId,
    string PartyNo,
    string? NameAr,
    string? NameEn,
    string PartyKind,
    string PartyStatus,
    string Status,
    string? StatusReason,
    string? PaymentTermsCode,
    int? CreditDays,
    decimal? CreditLimitAmount,
    bool DeliversToSites,
    int? LeadTimeDaysTypical,
    DateOnly? TaxRegistrationCheckedOn,
    DateTimeOffset? BlockedAt,
    Guid? BlockedBy,
    string? Notes,
    IReadOnlyList<SupplierContactSummary> Contacts);

public sealed record SupplierContactSummary(
    Guid Id,
    string FullName,
    string? JobTitle,
    string ContactType,
    string? Email,
    string? Phone,
    string Language,
    bool IsPrimary,
    bool IsActive);

public sealed record UpdateSupplierProfile(
    string? PaymentTermsCode = null,
    int? CreditDays = null,
    decimal? CreditLimitAmount = null,
    bool? DeliversToSites = null,
    int? LeadTimeDaysTypical = null,
    DateOnly? TaxRegistrationCheckedOn = null,
    string? Notes = null);

public sealed record ChangeSupplierStatus(
    string Status,
    string? Reason = null,
    string? ReasonCode = null);
