using Construction.Core.Core.Domain.Parties;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Parties;

/// <summary>COR-107-B plan - Domain Tests.</summary>
public sealed class PartyBankAccountDomainTests
{
    private const string EgyptianIban = "EG380019000500000000263180002"; // 29 chars, valid mod-97
    private readonly TenantId _tenant = TenantId.From(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private PartyBankAccount New(string bank = "NBE", string? iban = EgyptianIban, Guid? createdBy = null)
    {
        var a = PartyBankAccount.Create(Guid.NewGuid(), _tenant, Guid.NewGuid(), bank, "Al Noor", "EGP", iban: iban);
        a.CreatedBy = createdBy;
        return a;
    }

    [Fact]
    public void Create_ValidIban_EgyptianFormat_Succeeds()
    {
        var a = New();
        Assert.Equal(29, a.Iban!.Length);
        Assert.Equal(BankAccountStatus.PendingVerification, a.Status);
    }

    [Fact]
    public void Create_InvalidIban_ThrowsIbanInvalid()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => New(iban: "EG000019000500000000263180002"));
        Assert.Equal("core.party_bank_iban_invalid", ex.Code);
    }

    [Fact]
    public void Create_BlankBankName_ThrowsBankNameRequired()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => New(bank: " "));
        Assert.Equal("core.party_bank_name_required", ex.Code);
    }

    [Fact]
    public void Create_WithoutIban_Succeeds()
        => Assert.Null(New(iban: null).Iban);

    [Fact]
    public void Verify_BySameCreator_ThrowsSameUser()
    {
        var creator = Guid.NewGuid();
        var a = New(createdBy: creator);
        var ex = Assert.Throws<DomainRuleViolation>(() => a.Verify(creator, Now, VerificationMethod.BankLetter, null));
        Assert.Equal("core.party_review_same_user", ex.Code);
    }

    [Fact]
    public void Verify_ByAnotherUser_SetsVerified()
    {
        var a = New(createdBy: Guid.NewGuid());
        var verifier = Guid.NewGuid();
        a.Verify(verifier, Now, VerificationMethod.CallBack, null);
        Assert.Equal(BankAccountStatus.Verified, a.Status);
        Assert.Equal(verifier, a.VerifiedBy);
        Assert.Equal(VerificationMethod.CallBack, a.VerificationMethodValue);
    }

    [Fact]
    public void Verify_FromVerified_ThrowsInvalidTransition()
    {
        var a = New(createdBy: Guid.NewGuid());
        a.Verify(Guid.NewGuid(), Now, VerificationMethod.Document, null);
        var ex = Assert.Throws<DomainRuleViolation>(() => a.Verify(Guid.NewGuid(), Now, VerificationMethod.Document, null));
        Assert.Equal("core.party_invalid_transition", ex.Code);
    }

    [Fact]
    public void Reject_WithBlankReason_ThrowsReasonRequired()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => New().Reject(" "));
        Assert.Equal("core.party_block_reason_required", ex.Code);
    }

    [Fact]
    public void Reject_WithReason_SetsRejected()
    {
        var a = New();
        a.Reject("wrong holder");
        Assert.Equal(BankAccountStatus.Rejected, a.Status);
        Assert.Equal("wrong holder", a.RejectedReason);
    }

    [Fact]
    public void Deactivate_FromPendingVerification_ThrowsInvalidTransition()
    {
        var ex = Assert.Throws<DomainRuleViolation>(New().Deactivate);
        Assert.Equal("core.party_invalid_transition", ex.Code);
    }

    [Fact]
    public void Deactivate_FromVerified_SetsInactive()
    {
        var a = New(createdBy: Guid.NewGuid());
        a.Verify(Guid.NewGuid(), Now, VerificationMethod.PortalConfirmation, null);
        a.Deactivate();
        Assert.Equal(BankAccountStatus.Inactive, a.Status);
    }
}
