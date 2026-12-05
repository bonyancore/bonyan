using System.Text;
using System.Text.RegularExpressions;
using Construction.Kernel;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Parties;

public enum PartyBankAccountStatus { PendingVerification, Verified, Rejected, Superseded }

/// <summary>
/// IBAN validation using the ISO 13616 mod-97 checksum. This is a real arithmetic check,
/// not a format-only heuristic: an IBAN that passes here has a valid check digit pair.
/// </summary>
public static class IbanValidator
{
    public static bool TryNormalize(string? raw, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var candidate = Regex.Replace(raw, @"\s", string.Empty).ToUpperInvariant();
        if (candidate.Length < 5 || candidate.Length > 34) return false;
        if (!Regex.IsMatch(candidate, "^[A-Z]{2}[0-9]{2}[A-Z0-9]+$")) return false;

        // Move the four leading characters to the end, then expand letters to two digits.
        var rearranged = candidate[4..] + candidate[..4];
        var digits = new StringBuilder(rearranged.Length * 2);
        foreach (var c in rearranged)
        {
            if (c is >= '0' and <= '9') digits.Append(c);
            else if (c is >= 'A' and <= 'Z') digits.Append(c - 'A' + 10);
            else return false;
        }

        var remainder = 0;
        foreach (var ch in digits.ToString())
        {
            remainder = (remainder * 10 + (ch - '0')) % 97;
        }

        if (remainder != 1) return false;

        normalized = candidate;
        return true;
    }

    /// <summary>Last four characters only. Never returns enough to reconstruct the account.</summary>
    public static string Mask(string normalized) =>
        normalized.Length <= 4 ? new string('*', normalized.Length) : new string('*', normalized.Length - 4) + normalized[^4..];
}

/// <summary>
/// A party bank account. The account number is never stored in clear text: the aggregate holds
/// ciphertext produced by an <c>ISecretProtector</c>, a masked display form, and a keyed hash
/// used for duplicate detection. The domain never sees the plaintext after construction.
/// </summary>
public sealed class PartyBankAccount
{
    private PartyBankAccount() { }

    internal PartyBankAccount(
        Guid id,
        TenantId tenantId,
        Guid partyId,
        string bankName,
        string? branchName,
        string accountName,
        string currency,
        string encryptedIban,
        string maskedIban,
        string ibanHash)
    {
        Id = id;
        TenantId = tenantId;
        PartyId = partyId;
        BankName = bankName;
        BranchName = branchName;
        AccountName = accountName;
        Currency = currency;
        EncryptedIban = encryptedIban;
        MaskedIban = maskedIban;
        IbanHash = ibanHash;
        Status = PartyBankAccountStatus.PendingVerification;
    }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public Guid PartyId { get; private set; }
    public string BankName { get; private set; } = "";
    public string? BranchName { get; private set; }
    public string AccountName { get; private set; } = "";
    public string Currency { get; private set; } = "";
    public string EncryptedIban { get; private set; } = "";
    public string MaskedIban { get; private set; } = "";
    public string IbanHash { get; private set; } = "";
    public PartyBankAccountStatus Status { get; private set; }
    public Guid? EvidenceFileId { get; private set; }
    public DateTime? VerifiedAt { get; private set; }
    public Guid? VerifiedBy { get; private set; }
    public string? RejectionReason { get; private set; }
    public Guid? SupersededByAccountId { get; private set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    internal void Verify(Guid actor, DateTime at)
    {
        if (Status != PartyBankAccountStatus.PendingVerification) throw Party.Rule("core.party_bank_account_invalid_transition");
        if (actor == Guid.Empty) throw Party.Rule("core.party_bank_account_verifier_required");

        // BR-COR-26: the person who enters a bank account can never be the person who verifies it.
        // Without this, a single user can point payments at an account they control and approve it
        // themselves, which defeats the whole verification workflow.
        if (CreatedBy is { } creator && creator == actor)
            throw Party.Rule("core.party_bank_account_separation_required");

        Status = PartyBankAccountStatus.Verified;
        VerifiedAt = at;
        VerifiedBy = actor;
        RejectionReason = null;
    }

    internal void Reject(string reason)
    {
        if (Status != PartyBankAccountStatus.PendingVerification) throw Party.Rule("core.party_bank_account_invalid_transition");
        if (string.IsNullOrWhiteSpace(reason)) throw Party.Rule("core.party_reason_required");
        Status = PartyBankAccountStatus.Rejected;
        RejectionReason = reason.Trim();
    }

    internal void Supersede(Guid replacementAccountId)
    {
        if (Status is PartyBankAccountStatus.Superseded) throw Party.Rule("core.party_bank_account_invalid_transition");
        if (replacementAccountId == Guid.Empty || replacementAccountId == Id) throw Party.Rule("core.party_bank_account_replacement_invalid");
        Status = PartyBankAccountStatus.Superseded;
        SupersededByAccountId = replacementAccountId;
    }

    internal void AttachEvidence(Guid fileId)
    {
        if (fileId == Guid.Empty) throw Party.Rule("core.party_bank_account_evidence_invalid");
        EvidenceFileId = fileId;
    }

    /// <summary>
    /// Moves this account under another party during a merge. Only the owner changes: the ciphertext,
    /// the masked form, the fingerprint, the status and the verification trail all travel with it, so
    /// a verified account stays verified and an audit of the account is not broken by the merge.
    /// </summary>
    internal void MoveToParty(Guid partyId)
    {
        if (partyId == Guid.Empty) throw Party.Rule("core.party_merge_invalid");
        if (partyId == PartyId) return;
        PartyId = partyId;
    }
}
