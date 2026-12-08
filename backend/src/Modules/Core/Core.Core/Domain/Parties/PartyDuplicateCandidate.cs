namespace Construction.Core.Core.Domain.Parties;

public sealed class PartyDuplicateCandidate
{
    private PartyDuplicateCandidate() { }

    public Guid                   Id        { get; private set; }
    public Guid                   TenantId  { get; private set; }
    public Guid                   PartyAId  { get; private set; }
    public Guid                   PartyBId  { get; private set; }
    public DuplicateMatchType     MatchType { get; private set; }
    public decimal                Score     { get; private set; }
    public DuplicateCandidateStatus Status  { get; private set; }
    public Guid?                  ReviewedBy { get; private set; }
    public DateTimeOffset?        ReviewedAt { get; private set; }

    public static PartyDuplicateCandidate Create(
        Guid id, Guid tenantId, Guid partyAId, Guid partyBId,
        DuplicateMatchType matchType, decimal score)
    {
        // enforce a < b
        var (a, b) = partyAId.CompareTo(partyBId) < 0
            ? (partyAId, partyBId)
            : (partyBId, partyAId);

        return new PartyDuplicateCandidate {
            Id        = id,
            TenantId  = tenantId,
            PartyAId  = a,
            PartyBId  = b,
            MatchType = matchType,
            Score     = score,
            Status    = DuplicateCandidateStatus.Open
        };
    }

    public void Dismiss(Guid reviewedBy, DateTimeOffset now)
    {
        Status     = DuplicateCandidateStatus.Dismissed;
        ReviewedBy = reviewedBy;
        ReviewedAt = now;
    }

    public void Reopen()
    {
        Status     = DuplicateCandidateStatus.Open;
        ReviewedBy = null;
        ReviewedAt = null;
    }

    public void MarkMerged(Guid reviewedBy, DateTimeOffset now)
    {
        Status     = DuplicateCandidateStatus.Merged;
        ReviewedBy = reviewedBy;
        ReviewedAt = now;
    }
}
