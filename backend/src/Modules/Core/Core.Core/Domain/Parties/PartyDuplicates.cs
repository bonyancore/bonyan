using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Parties;

public enum PartyDuplicateStatus { Open, Confirmed, Dismissed }

/// <summary>
/// A suspected duplicate pair. The candidate is never created by a name-only comparison:
/// the caller supplies a score and the reason codes that produced it, so the record stays auditable.
/// </summary>
public sealed class PartyDuplicateCandidate
{
    private PartyDuplicateCandidate() { }

    internal PartyDuplicateCandidate(
        Guid id,
        TenantId tenantId,
        Guid primaryPartyId,
        Guid candidatePartyId,
        decimal score,
        string reasonCodes)
    {
        if (primaryPartyId == Guid.Empty || candidatePartyId == Guid.Empty) throw Party.Rule("core.party_duplicate_candidate_invalid");
        if (primaryPartyId == candidatePartyId) throw Party.Rule("core.party_duplicate_candidate_invalid");
        if (score is < 0 or > 100) throw Party.Rule("core.party_duplicate_candidate_invalid");
        if (string.IsNullOrWhiteSpace(reasonCodes)) throw Party.Rule("core.party_duplicate_candidate_invalid");

        Id = id;
        TenantId = tenantId;
        PrimaryPartyId = primaryPartyId;
        CandidatePartyId = candidatePartyId;
        Score = score;
        ReasonCodes = reasonCodes;
        Status = PartyDuplicateStatus.Open;
    }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public Guid PrimaryPartyId { get; private set; }
    public Guid CandidatePartyId { get; private set; }
    public decimal Score { get; private set; }
    public string ReasonCodes { get; private set; } = "";
    public PartyDuplicateStatus Status { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTime? ReviewedAt { get; private set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }

    internal void Confirm(Guid actor, DateTime at)
    {
        if (Status != PartyDuplicateStatus.Open) throw Party.Rule("core.party_duplicate_candidate_invalid_transition");
        if (actor == Guid.Empty) throw Party.Rule("core.party_duplicate_reviewer_required");
        Status = PartyDuplicateStatus.Confirmed;
        ReviewedBy = actor;
        ReviewedAt = at;
    }

    internal void Dismiss(Guid actor, DateTime at)
    {
        if (Status != PartyDuplicateStatus.Open) throw Party.Rule("core.party_duplicate_candidate_invalid_transition");
        if (actor == Guid.Empty) throw Party.Rule("core.party_duplicate_reviewer_required");
        Status = PartyDuplicateStatus.Dismissed;
        ReviewedBy = actor;
        ReviewedAt = at;
    }
}

/// <summary>
/// Append-only record of a completed merge. Rows are never updated or deleted; the merge target
/// and the reference counts are frozen at merge time so the history stays reconstructable.
/// </summary>
public sealed class PartyMergeLog
{
    private PartyMergeLog() { }

    internal PartyMergeLog(
        Guid id,
        TenantId tenantId,
        Guid sourcePartyId,
        Guid targetPartyId,
        string sourcePartyNo,
        string targetPartyNo,
        string reason,
        int reassignedProjectCount,
        Guid actor,
        DateTime at,
        int reassignedBankAccountCount = 0,
        int dismissedDuplicateCandidateCount = 0)
    {
        if (sourcePartyId == Guid.Empty || targetPartyId == Guid.Empty) throw Party.Rule("core.party_merge_invalid");
        if (sourcePartyId == targetPartyId) throw Party.Rule("core.party_merge_invalid");
        if (string.IsNullOrWhiteSpace(reason)) throw Party.Rule("core.party_reason_required");
        if (actor == Guid.Empty) throw Party.Rule("core.party_merge_actor_required");

        Id = id;
        TenantId = tenantId;
        SourcePartyId = sourcePartyId;
        TargetPartyId = targetPartyId;
        SourcePartyNo = sourcePartyNo;
        TargetPartyNo = targetPartyNo;
        Reason = reason.Trim();
        ReassignedProjectCount = reassignedProjectCount;
        ReassignedBankAccountCount = reassignedBankAccountCount;
        DismissedDuplicateCandidateCount = dismissedDuplicateCandidateCount;
        MergedBy = actor;
        MergedAt = at;
    }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public Guid SourcePartyId { get; private set; }
    public Guid TargetPartyId { get; private set; }
    public string SourcePartyNo { get; private set; } = "";
    public string TargetPartyNo { get; private set; } = "";
    public string Reason { get; private set; } = "";
    public int ReassignedProjectCount { get; private set; }
    public int ReassignedBankAccountCount { get; private set; }
    public int DismissedDuplicateCandidateCount { get; private set; }
    public Guid MergedBy { get; private set; }
    public DateTime MergedAt { get; private set; }
}
