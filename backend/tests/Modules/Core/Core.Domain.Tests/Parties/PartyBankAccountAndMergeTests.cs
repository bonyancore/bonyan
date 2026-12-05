using Construction.Core.Core.Domain.Parties;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Parties;

public sealed class PartyBankAccountAndMergeTests
{
    private static Party NewParty(string no = "PTY-0001") =>
        Party.Create(Guid.CreateVersion7(), TenantId.From(Guid.NewGuid()), no, PartyKind.Company,
            nameAr: null, nameEn: "Acme Contracting", countryCode: "SA", normalizedName: "acme contracting");

    private static void AddAccount(Party party, Guid id, string hash = "hash-1") =>
        party.AddBankAccount(id, "Bank", null, "Acme", "SAR", "cipher", "****1234", hash);

    [Fact]
    public void Bank_Account_Starts_Pending_Verification()
    {
        var party = NewParty();
        var accountId = Guid.CreateVersion7();
        AddAccount(party, accountId);

        var account = party.BankAccounts.Single();
        Assert.Equal(PartyBankAccountStatus.PendingVerification, account.Status);
        Assert.Null(account.VerifiedAt);
        Assert.Equal("****1234", account.MaskedIban);
    }

    [Fact]
    public void Duplicate_Iban_Hash_Is_Rejected()
    {
        var party = NewParty();
        AddAccount(party, Guid.CreateVersion7(), "same-hash");

        var ex = Assert.Throws<DomainRuleViolation>(() => AddAccount(party, Guid.CreateVersion7(), "same-hash"));
        Assert.Equal("core.party_bank_account_duplicate", ex.Code);
    }

    [Fact]
    public void Verify_Sets_Audit_Fields()
    {
        var party = NewParty();
        var accountId = Guid.CreateVersion7();
        AddAccount(party, accountId);
        var actor = Guid.NewGuid();
        var at = new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);

        party.VerifyBankAccount(accountId, actor, at);

        var account = party.BankAccounts.Single();
        Assert.Equal(PartyBankAccountStatus.Verified, account.Status);
        Assert.Equal(actor, account.VerifiedBy);
        Assert.Equal(at, account.VerifiedAt);
    }

    [Fact]
    public void Verify_Requires_A_Real_Actor()
    {
        var party = NewParty();
        var accountId = Guid.CreateVersion7();
        AddAccount(party, accountId);

        var ex = Assert.Throws<DomainRuleViolation>(() =>
            party.VerifyBankAccount(accountId, Guid.Empty, DateTime.UtcNow));
        Assert.Equal("core.party_bank_account_verifier_required", ex.Code);
    }

    [Fact]
    public void Verify_ByTheCreator_IsRejected()
    {
        // BR-COR-26: entering a bank account and verifying it must be two different people.
        // Otherwise one user can redirect payments to an account they control and approve it alone.
        var party = NewParty();
        var accountId = Guid.CreateVersion7();
        AddAccount(party, accountId);
        var creator = Guid.NewGuid();
        party.BankAccounts.Single().CreatedBy = creator;

        var ex = Assert.Throws<DomainRuleViolation>(() =>
            party.VerifyBankAccount(accountId, creator, DateTime.UtcNow));

        Assert.Equal("core.party_bank_account_separation_required", ex.Code);
        Assert.Equal(PartyBankAccountStatus.PendingVerification, party.BankAccounts.Single().Status);
    }

    [Fact]
    public void Verify_ByADifferentUser_IsAllowed()
    {
        var party = NewParty();
        var accountId = Guid.CreateVersion7();
        AddAccount(party, accountId);
        party.BankAccounts.Single().CreatedBy = Guid.NewGuid();

        party.VerifyBankAccount(accountId, Guid.NewGuid(), DateTime.UtcNow);

        Assert.Equal(PartyBankAccountStatus.Verified, party.BankAccounts.Single().Status);
    }

    [Fact]
    public void Reject_Requires_A_Reason()
    {
        var party = NewParty();
        var accountId = Guid.CreateVersion7();
        AddAccount(party, accountId);

        Assert.Throws<DomainRuleViolation>(() => party.RejectBankAccount(accountId, "  "));
    }

    [Fact]
    public void Reject_Records_Reason()
    {
        var party = NewParty();
        var accountId = Guid.CreateVersion7();
        AddAccount(party, accountId);

        party.RejectBankAccount(accountId, "IBAN does not match the bank letter");

        var account = party.BankAccounts.Single();
        Assert.Equal(PartyBankAccountStatus.Rejected, account.Status);
        Assert.Equal("IBAN does not match the bank letter", account.RejectionReason);
    }

    [Fact]
    public void Verified_Account_Cannot_Be_Verified_Twice()
    {
        var party = NewParty();
        var accountId = Guid.CreateVersion7();
        AddAccount(party, accountId);
        party.VerifyBankAccount(accountId, Guid.NewGuid(), DateTime.UtcNow);

        var ex = Assert.Throws<DomainRuleViolation>(() =>
            party.VerifyBankAccount(accountId, Guid.NewGuid(), DateTime.UtcNow));
        Assert.Equal("core.party_bank_account_invalid_transition", ex.Code);
    }

    [Fact]
    public void Supersede_Points_At_Replacement()
    {
        var party = NewParty();
        var oldId = Guid.CreateVersion7();
        var newId = Guid.CreateVersion7();
        AddAccount(party, oldId, "hash-old");
        AddAccount(party, newId, "hash-new");

        party.SupersedeBankAccount(oldId, newId);

        var oldAccount = party.BankAccounts.Single(a => a.Id == oldId);
        Assert.Equal(PartyBankAccountStatus.Superseded, oldAccount.Status);
        Assert.Equal(newId, oldAccount.SupersededByAccountId);
    }

    [Fact]
    public void Supersede_Rejects_Unknown_Replacement()
    {
        var party = NewParty();
        var accountId = Guid.CreateVersion7();
        AddAccount(party, accountId);

        var ex = Assert.Throws<DomainRuleViolation>(() =>
            party.SupersedeBankAccount(accountId, Guid.CreateVersion7()));
        Assert.Equal("core.party_bank_account_not_found", ex.Code);
    }

    [Fact]
    public void Bank_Accounts_Are_Blocked_On_A_Merged_Party()
    {
        var party = NewParty();
        party.MarkMergedInto(Guid.CreateVersion7());

        var ex = Assert.Throws<DomainRuleViolation>(() => AddAccount(party, Guid.CreateVersion7()));
        Assert.Equal("core.party_merged", ex.Code);
    }

    [Fact]
    public void MarkMergedInto_Sets_Status_And_Target()
    {
        var party = NewParty();
        var target = Guid.CreateVersion7();

        party.MarkMergedInto(target);

        Assert.Equal(PartyStatus.Merged, party.Status);
        Assert.Equal(target, party.MergedIntoId);
    }

    [Fact]
    public void MarkMergedInto_Rejects_Self_Merge()
    {
        var party = NewParty();
        var ex = Assert.Throws<DomainRuleViolation>(() => party.MarkMergedInto(party.Id));
        Assert.Equal("core.party_merge_invalid", ex.Code);
    }

    [Fact]
    public void MarkMergedInto_Rejects_Merging_Twice()
    {
        var party = NewParty();
        party.MarkMergedInto(Guid.CreateVersion7());

        var ex = Assert.Throws<DomainRuleViolation>(() => party.MarkMergedInto(Guid.CreateVersion7()));
        Assert.Equal("core.party_merged", ex.Code);
    }

    [Fact]
    public void Duplicate_Candidate_Rejects_Identical_Parties()
    {
        var id = Guid.CreateVersion7();
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            new PartyDuplicateCandidate(Guid.CreateVersion7(), TenantId.From(Guid.NewGuid()), id, id, 90m, "same_name"));
        Assert.Equal("core.party_duplicate_candidate_invalid", ex.Code);
    }

    [Fact]
    public void Duplicate_Candidate_Rejects_Out_Of_Range_Score()
    {
        Assert.Throws<DomainRuleViolation>(() =>
            new PartyDuplicateCandidate(Guid.CreateVersion7(), TenantId.From(Guid.NewGuid()),
                Guid.CreateVersion7(), Guid.CreateVersion7(), 101m, "same_name"));
    }

    [Fact]
    public void Duplicate_Candidate_Confirm_Records_Reviewer()
    {
        var candidate = new PartyDuplicateCandidate(Guid.CreateVersion7(), TenantId.From(Guid.NewGuid()),
            Guid.CreateVersion7(), Guid.CreateVersion7(), 88m, "same_identifier");
        var actor = Guid.NewGuid();

        candidate.Confirm(actor, DateTime.UtcNow);

        Assert.Equal(PartyDuplicateStatus.Confirmed, candidate.Status);
        Assert.Equal(actor, candidate.ReviewedBy);
    }

    [Fact]
    public void Reviewed_Candidate_Cannot_Be_Reviewed_Again()
    {
        var candidate = new PartyDuplicateCandidate(Guid.CreateVersion7(), TenantId.From(Guid.NewGuid()),
            Guid.CreateVersion7(), Guid.CreateVersion7(), 88m, "same_identifier");
        candidate.Dismiss(Guid.NewGuid(), DateTime.UtcNow);

        Assert.Throws<DomainRuleViolation>(() => candidate.Confirm(Guid.NewGuid(), DateTime.UtcNow));
    }

    [Fact]
    public void Merge_Log_Requires_A_Reason()
    {
        Assert.Throws<DomainRuleViolation>(() =>
            new PartyMergeLog(Guid.CreateVersion7(), TenantId.From(Guid.NewGuid()),
                Guid.CreateVersion7(), Guid.CreateVersion7(), "PTY-1", "PTY-2", "  ", 0, Guid.NewGuid(), DateTime.UtcNow));
    }

    [Fact]
    public void Merge_Log_Rejects_Self_Merge()
    {
        var id = Guid.CreateVersion7();
        Assert.Throws<DomainRuleViolation>(() =>
            new PartyMergeLog(Guid.CreateVersion7(), TenantId.From(Guid.NewGuid()),
                id, id, "PTY-1", "PTY-1", "duplicate", 0, Guid.NewGuid(), DateTime.UtcNow));
    }
}
