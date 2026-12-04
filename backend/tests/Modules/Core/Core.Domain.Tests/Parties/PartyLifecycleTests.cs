using Construction.Core.Core.Domain.Parties;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Parties;

public sealed class PartyLifecycleTests
{
    private readonly TenantId _tenant = TenantId.From(Guid.NewGuid());
    private static readonly DateTime BlockedAt = new(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);

    private Party NewParty(PartyStatus status = PartyStatus.PendingReview, Guid? creator = null) =>
        Party.Create(Guid.NewGuid(), _tenant, "PTY-0001", PartyKind.Company,
            "شركة النور", null, "EG", "النور", status).withCreator(creator);

    [Fact]
    public void Create_AllowsEitherLanguageName()
    {
        var party = Party.Create(Guid.NewGuid(), _tenant, "PTY-0001", PartyKind.Company,
            null, "Al Noor", "EG", "al noor", PartyStatus.PendingReview);

        Assert.Null(party.NameAr);
        Assert.Equal("Al Noor", party.NameEn);
    }

    [Fact]
    public void Create_WithoutAnyName_ThrowsNameRequired()
    {
        var error = Assert.Throws<DomainRuleViolation>(() => Party.Create(
            Guid.NewGuid(), _tenant, "PTY-0001", PartyKind.Company,
            null, " ", "EG", "", PartyStatus.PendingReview));

        Assert.Equal("core.party_name_required", error.Code);
    }

    [Fact]
    public void Approve_ByDifferentUser_MovesPendingPartyToActive()
    {
        var creator = Guid.NewGuid();
        var party = NewParty(creator: creator);
        party.CreatedBy = creator;

        party.Approve(Guid.NewGuid());

        Assert.Equal(PartyStatus.Active, party.Status);
    }

    [Fact]
    public void Approve_ByCreator_IsRejected()
    {
        var creator = Guid.NewGuid();
        var party = NewParty(creator: creator);
        party.CreatedBy = creator;

        var error = Assert.Throws<DomainRuleViolation>(() => party.Approve(creator));

        Assert.Equal("core.party_approval_separation_required", error.Code);
    }

    [Fact]
    public void Reject_RequiresReasonAndMovesPendingPartyToInactive()
    {
        var party = NewParty();
        party.Reject("Incomplete registration");

        Assert.Equal(PartyStatus.Inactive, party.Status);
        var blankReason = Assert.Throws<DomainRuleViolation>(() => NewParty().Reject(" "));
        Assert.Equal("core.party_reason_required", blankReason.Code);
    }

    [Fact]
    public void Block_RecordsScopeReasonAndActorAndUnblockClearsThem()
    {
        var party = NewParty(PartyStatus.Active);
        var actor = Guid.NewGuid();

        party.Block(PartyBlockScope.NewOrders, PartyBlockReasonCode.PoorPerformance, actor, BlockedAt);

        Assert.Equal(PartyStatus.Blocked, party.Status);
        Assert.Equal(PartyBlockScope.NewOrders, party.BlockScope);
        Assert.Equal(PartyBlockReasonCode.PoorPerformance, party.BlockReasonCode);
        Assert.Equal(actor, party.BlockedBy);
        Assert.Equal(BlockedAt, party.BlockedAt);

        party.Unblock("Review completed");

        Assert.Equal(PartyStatus.Active, party.Status);
        Assert.Null(party.BlockScope);
        Assert.Null(party.BlockReasonCode);
        Assert.Null(party.BlockedBy);
        Assert.Null(party.BlockedAt);
    }

    [Fact]
    public void Block_FromInactive_IsInvalidTransition()
    {
        var party = NewParty();
        party.Reject("Registration rejected");

        var error = Assert.Throws<DomainRuleViolation>(() => party.Block(
            PartyBlockScope.All, PartyBlockReasonCode.Legal, Guid.NewGuid(), BlockedAt));

        Assert.Equal("core.party_invalid_transition", error.Code);
    }

    [Fact]
    public void DeactivateAndReactivate_EnforceAllowedTransitions()
    {
        var party = NewParty(PartyStatus.Active);
        party.Deactivate();
        Assert.Equal(PartyStatus.Inactive, party.Status);

        party.Reactivate();
        Assert.Equal(PartyStatus.Active, party.Status);

        var error = Assert.Throws<DomainRuleViolation>(party.Reactivate);
        Assert.Equal("core.party_invalid_transition", error.Code);
    }

    [Fact]
    public void SupplierRoleStartsPendingQualification()
    {
        var party = NewParty(PartyStatus.Active);
        party.AddRole(PartyRoleType.Supplier, qualificationEnabled: true);

        var role = Assert.Single(party.Roles);
        Assert.Equal(PartyQualificationStatus.Pending, role.QualificationStatus);
    }

    [Fact]
    public void ClientRoleDoesNotRequireQualification()
    {
        var party = NewParty(PartyStatus.Active);
        party.AddRole(PartyRoleType.Client, qualificationEnabled: true);

        Assert.Equal(PartyQualificationStatus.NotRequired, Assert.Single(party.Roles).QualificationStatus);
    }

    [Fact]
    public void DuplicateIdentifierWithinParty_IsRejected()
    {
        var party = NewParty(PartyStatus.Active);
        party.AddIdentifier(PartyIdentifierType.TaxRegistration, "123", "123", null, null, null);

        var error = Assert.Throws<DomainRuleViolation>(() =>
            party.AddIdentifier(PartyIdentifierType.TaxRegistration, "123", "123", null, null, null));

        Assert.Equal("core.party_duplicate_identifier", error.Code);
    }

    [Fact]
    public void AddingPrimaryContactClearsPreviousPrimary()
    {
        var party = NewParty(PartyStatus.Active);
        party.AddContact("A", null, PartyContactType.Commercial, "A@EXAMPLE.COM", null, null, PartyLanguage.En, true);
        party.AddContact("B", null, PartyContactType.Commercial, "B@EXAMPLE.COM", null, null, PartyLanguage.En, true);

        Assert.Equal(2, party.Contacts.Count);
        Assert.Single(party.Contacts, c => c.IsPrimary);
        Assert.Equal("b@example.com", party.Contacts.Single(c => c.IsPrimary).Email);
    }
}

file static class PartyLifecycleTestExtensions
{
    public static Party withCreator(this Party party, Guid? creator)
    {
        party.CreatedBy = creator;
        return party;
    }
}
