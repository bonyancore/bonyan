using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Parties;

public enum PartyKind { Company, IndividualBusiness }
public enum PartyStatus { PendingReview, Active, Blocked, Inactive, Merged }
public enum PartyBlockScope { NewOrders, All }
public enum PartyBlockReasonCode { PoorPerformance, Legal, FraudSuspected, DocumentsExpired, ClientRequest, Other }
public enum PartyRoleType { Supplier, Subcontractor, Client, Bank, Consultant }
public enum PartyQualificationStatus { NotRequired, Pending, Approved, Conditional, Expired }
public enum PartyIdentifierType { TaxRegistration, CommercialRegister, TaxCard, VatRegistration, SocialInsurance, ContractorUnion, Other }
public enum PartyContactType { Commercial, Technical, Accounts, Legal, Site, Management }
public enum PartyLanguage { Ar, En }

public sealed class Party : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private readonly List<PartyRole> _roles = [];
    private readonly List<PartyIdentifier> _identifiers = [];
    private readonly List<PartyContact> _contacts = [];
    private readonly List<PartyBankAccount> _bankAccounts = [];
    private Party() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string PartyNo { get; private set; } = "";
    public PartyKind PartyKind { get; private set; }
    public string? NameAr { get; private set; }
    public string? NameEn { get; private set; }
    public string? LegalName { get; private set; }
    public string NormalizedName { get; private set; } = "";
    public PartyStatus Status { get; private set; }
    public Guid? MergedIntoId { get; private set; }
    public string CountryCode { get; private set; } = "";
    public string? City { get; private set; }
    public string? Governorate { get; private set; }
    public string? Address { get; private set; }
    public string? Website { get; private set; }
    public string? DefaultCurrency { get; private set; }
    public int? PaymentTermsDays { get; private set; }
    public decimal? CreditLimitAmount { get; private set; }
    public PartyBlockScope? BlockScope { get; private set; }
    public PartyBlockReasonCode? BlockReasonCode { get; private set; }
    public DateTime? BlockedAt { get; private set; }
    public Guid? BlockedBy { get; private set; }
    public decimal? RatingScore { get; private set; }
    public DateTime? RatingAsOf { get; private set; }
    public string? Notes { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public IReadOnlyCollection<PartyRole> Roles => _roles;
    public IReadOnlyCollection<PartyIdentifier> Identifiers => _identifiers;
    public IReadOnlyCollection<PartyContact> Contacts => _contacts;
    public IReadOnlyCollection<PartyBankAccount> BankAccounts => _bankAccounts;

    public static Party Create(Guid id, TenantId tenant, string partyNo, PartyKind kind, string? nameAr, string? nameEn,
        string countryCode, string normalizedName, PartyStatus initialStatus = PartyStatus.PendingReview)
    {
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(partyNo)) throw Rule("core.party_required_fields");
        tenant.EnsureValid();
        if (string.IsNullOrWhiteSpace(nameAr) && string.IsNullOrWhiteSpace(nameEn)) throw Rule("core.party_name_required");
        if (!Enum.IsDefined(kind) || !Enum.IsDefined(initialStatus) || initialStatus is not (PartyStatus.PendingReview or PartyStatus.Active)) throw Rule("core.party_invalid_value");
        if (string.IsNullOrWhiteSpace(countryCode)) throw Rule("core.party_country_required");
        if (string.IsNullOrWhiteSpace(normalizedName)) throw Rule("core.party_name_required");
        return new Party { Id = id, TenantId = tenant, PartyNo = partyNo.Trim(), PartyKind = kind,
            NameAr = Clean(nameAr), NameEn = Clean(nameEn), CountryCode = countryCode.Trim().ToUpperInvariant(),
            NormalizedName = normalizedName, Status = initialStatus };
    }

    public void Update(string? nameAr, string? nameEn, string? legalName, string normalizedName, string countryCode,
        string? city, string? governorate, string? address, string? website, string? defaultCurrency,
        int? paymentTermsDays, decimal? creditLimitAmount, string? notes)
    {
        if (Status is PartyStatus.Merged) throw Rule("core.party_merged");
        if (string.IsNullOrWhiteSpace(nameAr) && string.IsNullOrWhiteSpace(nameEn)) throw Rule("core.party_name_required");
        if (string.IsNullOrWhiteSpace(normalizedName)) throw Rule("core.party_name_required");
        if (string.IsNullOrWhiteSpace(countryCode)) throw Rule("core.party_country_required");
        if (paymentTermsDays < 0) throw Rule("core.party_payment_terms_invalid");
        if (creditLimitAmount < 0) throw Rule("core.party_credit_limit_invalid");
        NameAr = Clean(nameAr); NameEn = Clean(nameEn); LegalName = Clean(legalName); NormalizedName = normalizedName;
        CountryCode = countryCode.Trim().ToUpperInvariant(); City = Clean(city); Governorate = Clean(governorate);
        Address = Clean(address); Website = Clean(website); DefaultCurrency = Clean(defaultCurrency)?.ToUpperInvariant();
        PaymentTermsDays = paymentTermsDays; CreditLimitAmount = creditLimitAmount; Notes = Clean(notes);
    }

    public void Approve(Guid actor)
    { if (Status != PartyStatus.PendingReview) throw Rule("core.party_invalid_transition"); if (actor == Guid.Empty || actor == CreatedBy) throw Rule("core.party_approval_separation_required"); Status = PartyStatus.Active; }
    public void Reject(string reason)
    { RequireReason(reason); if (Status != PartyStatus.PendingReview) throw Rule("core.party_invalid_transition"); Status = PartyStatus.Inactive; }
    public void Block(PartyBlockScope scope, PartyBlockReasonCode reason, Guid actor, DateTime at)
    { if (Status != PartyStatus.Active) throw Rule("core.party_invalid_transition"); if (!Enum.IsDefined(scope) || !Enum.IsDefined(reason) || actor == Guid.Empty) throw Rule("core.party_block_details_required"); Status = PartyStatus.Blocked; BlockScope = scope; BlockReasonCode = reason; BlockedBy = actor; BlockedAt = at; }
    public void Unblock(string reason)
    { RequireReason(reason); if (Status != PartyStatus.Blocked) throw Rule("core.party_invalid_transition"); Status = PartyStatus.Active; BlockScope = null; BlockReasonCode = null; BlockedBy = null; BlockedAt = null; }
    public void Deactivate()
    { if (Status != PartyStatus.Active) throw Rule("core.party_invalid_transition"); Status = PartyStatus.Inactive; }
    public void Reactivate()
    { if (Status != PartyStatus.Inactive) throw Rule("core.party_invalid_transition"); Status = PartyStatus.Active; }

    public void AddRole(PartyRoleType role, bool qualificationEnabled = true)
    {
        if (!Enum.IsDefined(role)) throw Rule("core.party_role_invalid");
        if (Status is PartyStatus.Blocked or PartyStatus.Merged) throw Rule("core.party_not_mutable");
        if (_roles.Any(r => r.Role == role)) throw Rule("core.party_role_duplicate");
        var qualification = qualificationEnabled && role is PartyRoleType.Supplier or PartyRoleType.Subcontractor ? PartyQualificationStatus.Pending : PartyQualificationStatus.NotRequired;
        _roles.Add(new PartyRole(Guid.CreateVersion7(), TenantId, Id, role, qualification));
    }
    public void RemoveRole(Guid roleId)
    { var item = _roles.SingleOrDefault(x => x.Id == roleId) ?? throw Rule("core.party_role_not_found"); _roles.Remove(item); }
    public void UpdateQualification(Guid roleId, PartyQualificationStatus status, DateTime? until, Guid actor, DateTime at)
    { var role = _roles.SingleOrDefault(x => x.Id == roleId) ?? throw Rule("core.party_role_not_found"); role.SetQualification(status, until, actor, at); }
    public void AddIdentifier(PartyIdentifierType type, string value, string normalizedValue, string? issuedBy, DateTime? validTo, Guid? fileId)
    {
        if (!Enum.IsDefined(type) || string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(normalizedValue)) throw Rule("core.party_identifier_required");
        if (_identifiers.Any(i => i.IdType == type && i.NormalizedValue == normalizedValue)) throw Rule("core.party_duplicate_identifier");
        _identifiers.Add(new PartyIdentifier(Guid.CreateVersion7(), TenantId, Id, type, value.Trim(), normalizedValue, Clean(issuedBy), validTo, fileId));
    }
    public void UpdateIdentifier(Guid id, PartyIdentifierType type, string value, string normalizedValue, string? issuedBy, DateTime? validTo, Guid? fileId)
    { var item = _identifiers.SingleOrDefault(i => i.Id == id) ?? throw Rule("core.party_identifier_not_found"); item.Update(type, value, normalizedValue, issuedBy, validTo, fileId); }
    public void RemoveIdentifier(Guid id)
    { var item = _identifiers.SingleOrDefault(i => i.Id == id) ?? throw Rule("core.party_identifier_not_found"); _identifiers.Remove(item); }
    public void AddContact(string fullName, string? jobTitle, PartyContactType type, string? email, string? phone, string? whatsappPhone, PartyLanguage language, bool primary)
    { if (string.IsNullOrWhiteSpace(fullName) || !Enum.IsDefined(type) || !Enum.IsDefined(language)) throw Rule("core.party_contact_required"); if (primary) foreach (var c in _contacts) c.SetPrimary(false); _contacts.Add(new PartyContact(Guid.CreateVersion7(), TenantId, Id, fullName.Trim(), Clean(jobTitle), type, email, phone, whatsappPhone, language, primary)); }
    public void UpdateContact(Guid id, string fullName, string? jobTitle, PartyContactType type, string? email, string? phone, string? whatsappPhone, PartyLanguage language, bool primary)
    { var item = _contacts.SingleOrDefault(c => c.Id == id) ?? throw Rule("core.party_contact_not_found"); if (primary) foreach (var c in _contacts.Where(c => c.Id != id)) c.SetPrimary(false); item.Update(fullName, jobTitle, type, email, phone, whatsappPhone, language, primary); }
    public void DeactivateContact(Guid id) { var item = _contacts.SingleOrDefault(c => c.Id == id) ?? throw Rule("core.party_contact_not_found"); item.Deactivate(); }

    public void AddBankAccount(Guid id, string bankName, string? branchName, string accountName, string currency,
        string encryptedIban, string maskedIban, string ibanHash)
    {
        if (Status is PartyStatus.Merged) throw Rule("core.party_merged");
        if (string.IsNullOrWhiteSpace(bankName) || string.IsNullOrWhiteSpace(accountName) || string.IsNullOrWhiteSpace(currency)) throw Rule("core.party_bank_account_required");
        if (string.IsNullOrWhiteSpace(encryptedIban) || string.IsNullOrWhiteSpace(maskedIban) || string.IsNullOrWhiteSpace(ibanHash)) throw Rule("core.party_bank_account_required");
        if (_bankAccounts.Any(a => a.IbanHash == ibanHash && a.Status != PartyBankAccountStatus.Superseded)) throw Rule("core.party_bank_account_duplicate");
        _bankAccounts.Add(new PartyBankAccount(id, TenantId, Id, bankName.Trim(), Clean(branchName), accountName.Trim(), currency.Trim().ToUpperInvariant(), encryptedIban, maskedIban, ibanHash));
    }

    public void VerifyBankAccount(Guid accountId, Guid actor, DateTime at)
    { var item = BankAccount(accountId); item.Verify(actor, at); }

    public void RejectBankAccount(Guid accountId, string reason)
    { var item = BankAccount(accountId); item.Reject(reason); }

    public void SupersedeBankAccount(Guid accountId, Guid replacementAccountId)
    {
        var item = BankAccount(accountId);
        if (replacementAccountId != Guid.Empty && _bankAccounts.All(a => a.Id != replacementAccountId)) throw Rule("core.party_bank_account_not_found");
        item.Supersede(replacementAccountId);
    }

    public void AttachBankAccountEvidence(Guid accountId, Guid fileId)
    { var item = BankAccount(accountId); item.AttachEvidence(fileId); }

    /// <summary>
    /// Marks this party as merged into <paramref name="targetPartyId"/>. The caller is responsible for
    /// reassigning external references and for writing the merge log; this only moves the aggregate state.
    /// </summary>
    public void MarkMergedInto(Guid targetPartyId)
    {
        if (Status is PartyStatus.Merged) throw Rule("core.party_merged");
        if (targetPartyId == Guid.Empty || targetPartyId == Id) throw Rule("core.party_merge_invalid");
        Status = PartyStatus.Merged;
        MergedIntoId = targetPartyId;
    }

    /// <summary>
    /// Moves every bank account of a party being merged into the target party, so the surviving party
    /// keeps the payment details instead of leaving them stranded on a merged record.
    ///
    /// <para>
    /// The fingerprint index is unique per tenant, so an account whose fingerprint the target already
    /// holds cannot be moved. That duplicate is superseded and pointed at the target's live account
    /// rather than dropped: the history stays complete and no verified account silently disappears.
    /// </para>
    /// </summary>
    /// <returns>The number of accounts moved onto this party.</returns>
    internal int AdoptBankAccountsFrom(IReadOnlyCollection<PartyBankAccount> incoming)
    {
        var moved = 0;
        foreach (var account in incoming)
        {
            var existing = _bankAccounts.FirstOrDefault(a =>
                a.IbanHash == account.IbanHash && a.Status != PartyBankAccountStatus.Superseded);

            if (existing is not null)
            {
                // Same account on both sides. Keep the one that can actually be paid to: a rejected
                // account on the target must not win over a verified account arriving from the source.
                if (existing.Status is PartyBankAccountStatus.Rejected &&
                    account.Status is PartyBankAccountStatus.Verified)
                {
                    existing.Supersede(account.Id);
                    account.MoveToParty(Id);
                    _bankAccounts.Add(account);
                    moved++;
                    continue;
                }

                account.Supersede(existing.Id);
                continue;
            }

            account.MoveToParty(Id);
            _bankAccounts.Add(account);
            moved++;
        }

        return moved;
    }

    private PartyBankAccount BankAccount(Guid accountId)
    {
        if (Status is PartyStatus.Merged) throw Rule("core.party_merged");
        return _bankAccounts.SingleOrDefault(a => a.Id == accountId) ?? throw Rule("core.party_bank_account_not_found");
    }

    public static DomainRuleViolation Rule(string code) => new(code);
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static void RequireReason(string reason) { if (string.IsNullOrWhiteSpace(reason)) throw Rule("core.party_reason_required"); }
}

public sealed class PartyRole
{
    private PartyRole() { }
    internal PartyRole(Guid id, TenantId tenantId, Guid partyId, PartyRoleType role, PartyQualificationStatus qualification) { Id=id; TenantId=tenantId; PartyId=partyId; Role=role; QualificationStatus=qualification; }
    public Guid Id { get; private set; } public TenantId TenantId { get; private set; } public Guid PartyId { get; private set; } public PartyRoleType Role { get; private set; }
    public PartyQualificationStatus QualificationStatus { get; private set; } public DateTime? QualifiedUntil { get; private set; } public DateTime? QualifiedAt { get; private set; } public Guid? QualifiedBy { get; private set; }
    internal void SetQualification(PartyQualificationStatus status, DateTime? until, Guid actor, DateTime at) { if (!Enum.IsDefined(status) || actor == Guid.Empty) throw Party.Rule("core.party_qualification_invalid"); QualificationStatus=status; QualifiedUntil=until; QualifiedAt=at; QualifiedBy=actor; }
}
public sealed class PartyIdentifier
{
    private PartyIdentifier() { }
    internal PartyIdentifier(Guid id, TenantId tenantId, Guid partyId, PartyIdentifierType type, string value, string normalized, string? issuedBy, DateTime? validTo, Guid? fileId) { Id=id; TenantId=tenantId; PartyId=partyId; IdType=type; Value=value; NormalizedValue=normalized; IssuedBy=issuedBy; ValidTo=validTo; FileId=fileId; }
    public Guid Id { get; private set; } public TenantId TenantId { get; private set; } public Guid PartyId { get; private set; } public PartyIdentifierType IdType { get; private set; } public string Value { get; private set; }=""; public string NormalizedValue { get; private set; }=""; public string? IssuedBy { get; private set; } public DateTime? ValidTo { get; private set; } public Guid? FileId { get; private set; }
    internal void Update(PartyIdentifierType type, string value, string normalized, string? issuedBy, DateTime? validTo, Guid? fileId) { if (!Enum.IsDefined(type) || string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(normalized)) throw Party.Rule("core.party_identifier_required"); IdType=type; Value=value.Trim(); NormalizedValue=normalized; IssuedBy=string.IsNullOrWhiteSpace(issuedBy)?null:issuedBy.Trim(); ValidTo=validTo; FileId=fileId; }
}
public sealed class PartyContact
{
    private PartyContact() { }
    internal PartyContact(Guid id, TenantId tenantId, Guid partyId, string fullName, string? jobTitle, PartyContactType type, string? email, string? phone, string? whatsapp, PartyLanguage language, bool primary) { Id=id; TenantId=tenantId; PartyId=partyId; Update(fullName,jobTitle,type,email,phone,whatsapp,language,primary); IsActive=true; }
    public Guid Id { get; private set; } public TenantId TenantId { get; private set; } public Guid PartyId { get; private set; } public string FullName { get; private set; }=""; public string? JobTitle { get; private set; } public PartyContactType ContactType { get; private set; } public string? Email { get; private set; } public string? Phone { get; private set; } public string? WhatsappPhone { get; private set; } public PartyLanguage Language { get; private set; } public bool IsPrimary { get; private set; } public bool IsActive { get; private set; } public DateTime CreatedAt { get; set; } public Guid? CreatedBy { get; set; } public DateTime UpdatedAt { get; set; } public Guid? UpdatedBy { get; set; }
    internal void SetPrimary(bool value) => IsPrimary=value;
    internal void Update(string fullName,string? jobTitle,PartyContactType type,string? email,string? phone,string? whatsapp,PartyLanguage language,bool primary) { if (string.IsNullOrWhiteSpace(fullName)||!Enum.IsDefined(type)||!Enum.IsDefined(language)) throw Party.Rule("core.party_contact_required"); FullName=fullName.Trim(); JobTitle=jobTitle; ContactType=type; Email=string.IsNullOrWhiteSpace(email)?null:email.Trim().ToLowerInvariant(); Phone=phone; WhatsappPhone=whatsapp; Language=language; IsPrimary=primary; }
    internal void Deactivate() => IsActive=false;
}

public static class PartyEnumExtensions
{
    public static string ToDbValue(this Enum value) => Regex.Replace(value.ToString(), "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant();
    public static T Parse<T>(string value) where T : struct, Enum
    { var parsed = Enum.GetValues<T>().FirstOrDefault(x => x.ToDbValue() == value); if (parsed.ToDbValue() == value) return parsed; throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown party enum value."); }
}
