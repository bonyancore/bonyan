using Construction.Core.Core.Domain.Parties;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Parties;

/// <summary>COR-107-C plan - Domain Tests.</summary>
public sealed class PartyMergeDomainTests
{
    private readonly TenantId _tenant = TenantId.From(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private Party NewParty() =>
        Party.Create(Guid.NewGuid(), _tenant, "PTY-0001", PartyKind.Company, "noor", "EG", false, nameEn: "Noor");

    [Fact]
    public void MarkAsMerged_ValidIds_SetsStatusMerged()
    {
        var party = NewParty();
        var into = Guid.NewGuid();
        party.MarkAsMerged(into);
        Assert.Equal(PartyStatus.Merged, party.Status);
        Assert.Equal(into, party.MergedIntoId);
    }

    [Fact]
    public void MarkAsMerged_SameId_ThrowsMergeSelf()
    {
        var party = NewParty();
        var ex = Assert.Throws<DomainRuleViolation>(() => party.MarkAsMerged(party.Id));
        Assert.Equal("core.party_merge_self", ex.Code);
    }

    [Fact]
    public void MarkAsMerged_AlreadyMerged_ThrowsAlreadyMerged()
    {
        var party = NewParty();
        party.MarkAsMerged(Guid.NewGuid());
        var ex = Assert.Throws<DomainRuleViolation>(() => party.MarkAsMerged(Guid.NewGuid()));
        Assert.Equal("core.party_already_merged", ex.Code);
    }

    [Fact]
    public void DuplicateCandidate_AlwaysOrdersABeforeB()
    {
        var x = Guid.NewGuid();
        var y = Guid.NewGuid();
        var c = PartyDuplicateCandidate.Create(Guid.NewGuid(), Guid.NewGuid(), x, y, DuplicateMatchType.TaxId, 100m);
        Assert.True(c.PartyAId.CompareTo(c.PartyBId) < 0);
        var reversed = PartyDuplicateCandidate.Create(Guid.NewGuid(), Guid.NewGuid(), y, x, DuplicateMatchType.TaxId, 100m);
        Assert.Equal(c.PartyAId, reversed.PartyAId);
        Assert.Equal(c.PartyBId, reversed.PartyBId);
    }

    [Fact]
    public void DuplicateCandidate_Dismiss_SetsStatus()
    {
        var c = PartyDuplicateCandidate.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DuplicateMatchType.NameSimilar, 80m);
        var reviewer = Guid.NewGuid();
        c.Dismiss(reviewer, Now);
        Assert.Equal(DuplicateCandidateStatus.Dismissed, c.Status);
        Assert.Equal(reviewer, c.ReviewedBy);
        Assert.Equal(Now, c.ReviewedAt);
    }

    [Fact]
    public void DuplicateCandidate_MarkMerged_SetsStatus()
    {
        var c = PartyDuplicateCandidate.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DuplicateMatchType.Phone, 90m);
        c.MarkMerged(Guid.NewGuid(), Now);
        Assert.Equal(DuplicateCandidateStatus.Merged, c.Status);
    }

    [Fact]
    public void MergeLog_SameIds_Throws()
    {
        var id = Guid.NewGuid();
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            MergeLog.Create(Guid.NewGuid(), Guid.NewGuid(), "party", id, id, Guid.NewGuid(), Now, "dup", "{}", Now.AddHours(24)));
        Assert.Equal("core.party_merge_self", ex.Code);
    }
}
