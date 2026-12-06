using Construction.Core.Core.Domain.Parties;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Parties;

/// <summary>COR-107 plan §7 - Domain Tests.</summary>
public sealed class PartyDomainTests
{
    private readonly TenantId _tenant = TenantId.From(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private Party NewParty(bool requiresReview = false, string? nameAr = "شركة النور", string? nameEn = null,
        int? paymentTermsDays = null, Guid? createdBy = null)
    {
        var party = Party.Create(Guid.NewGuid(), _tenant, "PTY-0001", PartyKind.Company, "النور", "EG",
            requiresReview, nameAr, nameEn, paymentTermsDays: paymentTermsDays);
        party.CreatedBy = createdBy;
        return party;
    }

    [Theory]
    [InlineData(false, PartyStatus.Active)]
    [InlineData(true, PartyStatus.PendingReview)]
    public void Create_ValidParty_WithNameAr_Succeeds(bool requiresReview, PartyStatus expected)
    {
        var party = NewParty(requiresReview);
        Assert.Equal(expected, party.Status);
        Assert.Equal("شركة النور", party.NameAr);
    }

    [Fact]
    public void Create_BothNamesNull_ThrowsNameRequired()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => NewParty(nameAr: null, nameEn: null));
        Assert.Equal("core.party_name_required", ex.Code);
    }

    [Fact]
    public void Create_NegativePaymentTerms_ThrowsInvalid()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => NewParty(paymentTermsDays: -1));
        Assert.Equal("core.party_payment_terms_invalid", ex.Code);
    }

    [Fact]
    public void Approve_ByCreator_ThrowsSameUser()
    {
        var creator = Guid.NewGuid();
        var party = NewParty(requiresReview: true, createdBy: creator);
        var ex = Assert.Throws<DomainRuleViolation>(() => party.Approve(creator));
        Assert.Equal("core.party_review_same_user", ex.Code);
    }

    [Fact]
    public void Approve_ByAnotherUser_SetsActive()
    {
        var party = NewParty(requiresReview: true, createdBy: Guid.NewGuid());
        party.Approve(Guid.NewGuid());
        Assert.Equal(PartyStatus.Active, party.Status);
    }

    [Fact]
    public void Approve_FromActive_ThrowsInvalidTransition()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => NewParty().Approve(Guid.NewGuid()));
        Assert.Equal("core.party_invalid_transition", ex.Code);
    }

    [Fact]
    public void Reject_FromActive_ThrowsInvalidTransition()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => NewParty().Reject("no"));
        Assert.Equal("core.party_invalid_transition", ex.Code);
    }

    [Fact]
    public void Reject_FromPendingReview_SetsInactiveAndKeepsReason()
    {
        var party = NewParty(requiresReview: true);
        party.Reject("incomplete documents");
        Assert.Equal(PartyStatus.Inactive, party.Status);
        Assert.Equal("incomplete documents", party.Notes);
    }

    [Fact]
    public void Block_FromActive_SetsBlockedWithScope()
    {
        var party = NewParty();
        var actor = Guid.NewGuid();
        party.Block(BlockScope.NewOrders, BlockReasonCode.Legal, actor, Now);
        Assert.Equal(PartyStatus.Blocked, party.Status);
        Assert.Equal(BlockScope.NewOrders, party.BlockScopeValue);
        Assert.Equal(BlockReasonCode.Legal, party.BlockReasonCodeValue);
        Assert.Equal(actor, party.BlockedBy);
        Assert.Equal(Now, party.BlockedAt);
    }

    [Fact]
    public void Block_FromInactive_ThrowsInvalidTransition()
    {
        var party = NewParty();
        party.Deactivate();
        var ex = Assert.Throws<DomainRuleViolation>(() => party.Block(BlockScope.All, BlockReasonCode.Other, Guid.NewGuid(), Now));
        Assert.Equal("core.party_invalid_transition", ex.Code);
    }

    [Fact]
    public void Unblock_FraudSuspected_ThrowsForbidden()
    {
        var party = NewParty();
        party.Block(BlockScope.All, BlockReasonCode.FraudSuspected, Guid.NewGuid(), Now);
        var ex = Assert.Throws<DomainRuleViolation>(() => party.Unblock(Guid.NewGuid()));
        Assert.Equal("core.party_unblock_forbidden", ex.Code);
    }

    [Fact]
    public void Unblock_FraudSuspected_ByOwnerExecutive_SetsActive()
    {
        var party = NewParty();
        party.Block(BlockScope.All, BlockReasonCode.FraudSuspected, Guid.NewGuid(), Now);
        party.Unblock(Guid.NewGuid(), actorIsOwnerExecutive: true);
        Assert.Equal(PartyStatus.Active, party.Status);
    }

    [Fact]
    public void Unblock_NormalBlock_SetsActive()
    {
        var party = NewParty();
        party.Block(BlockScope.NewOrders, BlockReasonCode.PoorPerformance, Guid.NewGuid(), Now);
        party.Unblock(Guid.NewGuid());
        Assert.Equal(PartyStatus.Active, party.Status);
        Assert.Null(party.BlockScopeValue);
        Assert.Null(party.BlockReasonCodeValue);
        Assert.Null(party.BlockedAt);
        Assert.Null(party.BlockedBy);
    }

    [Fact]
    public void Deactivate_FromBlocked_ThrowsInvalidTransition()
    {
        var party = NewParty();
        party.Block(BlockScope.All, BlockReasonCode.Other, Guid.NewGuid(), Now);
        var ex = Assert.Throws<DomainRuleViolation>(party.Deactivate);
        Assert.Equal("core.party_invalid_transition", ex.Code);
    }

    [Fact]
    public void Deactivate_FromActive_SetsInactive()
    {
        var party = NewParty();
        party.Deactivate();
        Assert.Equal(PartyStatus.Inactive, party.Status);
    }

    [Fact]
    public void Reactivate_FromActive_ThrowsInvalidTransition()
    {
        var ex = Assert.Throws<DomainRuleViolation>(NewParty().Reactivate);
        Assert.Equal("core.party_invalid_transition", ex.Code);
    }

    [Fact]
    public void Reactivate_FromInactive_SetsActive()
    {
        var party = NewParty();
        party.Deactivate();
        party.Reactivate();
        Assert.Equal(PartyStatus.Active, party.Status);
    }

    [Fact]
    public void UpdateDetails_ClearsNormalizedName()
    {
        var party = NewParty();
        party.UpdateDetails("شركة الأمل", null, null, "الأمل", null, null, null, null, null, null, null, null);
        Assert.Equal("الأمل", party.NormalizedName);
    }

    [Fact]
    public void UpdateDetails_BothNamesNull_ThrowsNameRequired()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            NewParty().UpdateDetails(null, null, null, "x", null, null, null, null, null, null, null, null));
        Assert.Equal("core.party_name_required", ex.Code);
    }

    [Fact]
    public void EnumRoundtrip_AllPartyStatuses()
    {
        foreach (var v in Enum.GetValues<PartyStatus>())
            Assert.Equal(v, PartyEnumExtensions.ParsePartyStatus(v.ToDbValue()));
    }

    [Fact]
    public void EnumRoundtrip_AllPartyRoles()
    {
        foreach (var v in Enum.GetValues<PartyRoleType>())
            Assert.Equal(v, PartyEnumExtensions.ParsePartyRole(v.ToDbValue()));
    }

    [Fact]
    public void EnumRoundtrip_AllIdentifierTypes()
    {
        foreach (var v in Enum.GetValues<IdentifierType>())
            Assert.Equal(v, PartyEnumExtensions.ParseIdentifierType(v.ToDbValue()));
    }

    [Fact]
    public void EnumRoundtrip_EveryOtherEnum()
    {
        foreach (var v in Enum.GetValues<PartyKind>()) Assert.Equal(v, PartyEnumExtensions.ParsePartyKind(v.ToDbValue()));
        foreach (var v in Enum.GetValues<QualificationStatus>()) Assert.Equal(v, PartyEnumExtensions.ParseQualificationStatus(v.ToDbValue()));
        foreach (var v in Enum.GetValues<BlockScope>()) Assert.Equal(v, PartyEnumExtensions.ParseBlockScope(v.ToDbValue()));
        foreach (var v in Enum.GetValues<BlockReasonCode>()) Assert.Equal(v, PartyEnumExtensions.ParseBlockReasonCode(v.ToDbValue()));
        foreach (var v in Enum.GetValues<ContactType>()) Assert.Equal(v, PartyEnumExtensions.ParseContactType(v.ToDbValue()));
        foreach (var v in Enum.GetValues<BankAccountStatus>()) Assert.Equal(v, PartyEnumExtensions.ParseBankAccountStatus(v.ToDbValue()));
        foreach (var v in Enum.GetValues<VerificationMethod>()) Assert.Equal(v, PartyEnumExtensions.ParseVerificationMethod(v.ToDbValue()));
        foreach (var v in Enum.GetValues<DuplicateMatchType>()) Assert.Equal(v, PartyEnumExtensions.ParseDuplicateMatchType(v.ToDbValue()));
        foreach (var v in Enum.GetValues<DuplicateCandidateStatus>()) Assert.Equal(v, PartyEnumExtensions.ParseDuplicateCandidateStatus(v.ToDbValue()));
    }

    [Fact]
    public void Parse_UnknownValue_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => PartyEnumExtensions.ParsePartyStatus("nope"));

    [Fact]
    public void PartyIdentifier_BlankValue_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            PartyIdentifier.Create(Guid.NewGuid(), _tenant, Guid.NewGuid(), IdentifierType.TaxRegistration, "  ", ""));
        Assert.Equal("core.party_identifier_invalid", ex.Code);
    }

    [Fact]
    public void PartyContact_BlankFullName_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            PartyContact.Create(Guid.NewGuid(), _tenant, Guid.NewGuid(), " ", ContactType.Commercial, true));
        Assert.Equal("core.party_contact_name_required", ex.Code);
    }

    [Fact]
    public void PartyContact_LowercasesEmail()
    {
        var c = PartyContact.Create(Guid.NewGuid(), _tenant, Guid.NewGuid(), "Ali", ContactType.Commercial, true, email: " Ali@Example.COM ");
        Assert.Equal("ali@example.com", c.Email);
    }

    [Fact]
    public void PartyRole_SupplierWithQualification_SetsPending()
    {
        var r = PartyRole.Create(Guid.NewGuid(), _tenant, Guid.NewGuid(), PartyRoleType.Supplier, qualificationEnabled: true);
        Assert.Equal(QualificationStatus.Pending, r.QualificationStatus);
    }

    [Fact]
    public void PartyRole_ClientWithQualification_SetsNotRequired()
    {
        var r = PartyRole.Create(Guid.NewGuid(), _tenant, Guid.NewGuid(), PartyRoleType.Client, qualificationEnabled: true);
        Assert.Equal(QualificationStatus.NotRequired, r.QualificationStatus);
    }

    [Fact]
    public void PartyRole_SupplierWithoutQualification_SetsNotRequired()
    {
        var r = PartyRole.Create(Guid.NewGuid(), _tenant, Guid.NewGuid(), PartyRoleType.Supplier, qualificationEnabled: false);
        Assert.Equal(QualificationStatus.NotRequired, r.QualificationStatus);
    }
}
