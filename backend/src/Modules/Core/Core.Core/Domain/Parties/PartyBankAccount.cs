using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Parties;

public sealed class PartyBankAccount : ITenantScopedEntity, IAuditableEntity
{
    private PartyBankAccount() { }

    public Guid                  Id                 { get; private set; }
    public TenantId              TenantId           { get; set; }
    public Guid                  PartyId            { get; private set; }
    public Guid?                 BankPartyId        { get; private set; }
    public string                BankName           { get; private set; } = default!;
    public string?               Branch             { get; private set; }
    public string                AccountName        { get; private set; } = default!;
    public string?               AccountNo          { get; private set; }   // encrypted at rest
    public string?               AccountNoHash      { get; private set; }   // for uniqueness
    public string?               Iban               { get; private set; }
    public string?               Swift              { get; private set; }
    public string                Currency           { get; private set; } = default!;
    public bool                  IsPrimary          { get; private set; }
    public BankAccountStatus     Status             { get; private set; }
    public VerificationMethod?   VerificationMethodValue { get; private set; }
    public Guid?                 EvidenceFileId     { get; private set; }
    public Guid?                 VerifiedBy         { get; private set; }
    public DateTimeOffset?       VerifiedAt         { get; private set; }
    public Guid?                 ReplacesId         { get; private set; }
    public string?               RejectedReason     { get; private set; }

    public DateTime  CreatedAt { get; set; }
    public Guid?     CreatedBy { get; set; }
    public DateTime  UpdatedAt { get; set; }
    public Guid?     UpdatedBy { get; set; }

    public static PartyBankAccount Create(
        Guid id, TenantId tenantId, Guid partyId, string bankName,
        string accountName, string currency,
        Guid? bankPartyId = null, string? branch = null,
        string? accountNo = null, string? accountNoHash = null,
        string? iban = null, string? swift = null,
        bool isPrimary = false, Guid? replacesId = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Id cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        if (string.IsNullOrWhiteSpace(bankName))
            throw new DomainRuleViolation("core.party_bank_name_required");
        if (string.IsNullOrWhiteSpace(accountName))
            throw new DomainRuleViolation("core.party_bank_account_name_required");
        if (iban is not null && !IsValidIban(iban))
            throw new DomainRuleViolation("core.iban_invalid");

        return new PartyBankAccount {
            Id               = id,
            TenantId         = tenantId,
            PartyId          = partyId,
            BankPartyId      = bankPartyId,
            BankName         = bankName.Trim(),
            Branch           = branch?.Trim(),
            AccountName      = accountName.Trim(),
            AccountNo        = accountNo,
            AccountNoHash    = accountNoHash,
            Iban             = iban?.Trim().ToUpperInvariant(),
            Swift            = swift?.Trim().ToUpperInvariant(),
            Currency         = currency.Trim(),
            IsPrimary        = isPrimary,
            Status           = BankAccountStatus.PendingVerification,
            ReplacesId       = replacesId
        };
    }

    public void Verify(Guid verifiedBy, DateTimeOffset now,
        VerificationMethod method, Guid? evidenceFileId)
    {
        if (Status != BankAccountStatus.PendingVerification)
            throw new DomainRuleViolation("core.party_invalid_transition");
        if (verifiedBy == CreatedBy)
            throw new DomainRuleViolation("core.bank_verifier_same_as_creator");
        Status                   = BankAccountStatus.Verified;
        VerificationMethodValue  = method;
        EvidenceFileId           = evidenceFileId;
        VerifiedBy               = verifiedBy;
        VerifiedAt               = now;
    }

    public void Reject(string reason)
    {
        if (Status != BankAccountStatus.PendingVerification)
            throw new DomainRuleViolation("core.party_invalid_transition");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("core.party_block_reason_required");
        Status         = BankAccountStatus.Rejected;
        RejectedReason = reason.Trim();
    }

    public void Deactivate()
    {
        if (Status != BankAccountStatus.Verified)
            throw new DomainRuleViolation("core.party_invalid_transition");
        Status = BankAccountStatus.Inactive;
    }

    public void MoveTo(Guid partyId) => PartyId = partyId;
    public void SetPrimary() => IsPrimary = true;
    public void ClearPrimary() => IsPrimary = false;

    /// <summary>IBAN mod-97 check (Spec BR-COR-26).</summary>
    private static bool IsValidIban(string iban)
    {
        var clean = iban.Replace(" ", "").ToUpperInvariant();
        if (clean.Length < 15 || !clean.All(char.IsAsciiLetterOrDigit)) return false;
        // BR-COR-27: an Egyptian IBAN is exactly 29 characters.
        if (clean.StartsWith("EG", StringComparison.Ordinal) && clean.Length != 29) return false;
        var rearranged = clean[4..] + clean[..4];
        var numeric = string.Concat(rearranged.Select(c =>
            char.IsLetter(c) ? (c - 'A' + 10).ToString(System.Globalization.CultureInfo.InvariantCulture) : c.ToString()));
        var mod = numeric.Aggregate(0L, (carry, c) =>
            (carry * 10 + (c - '0')) % 97);
        return mod == 1;
    }
}
