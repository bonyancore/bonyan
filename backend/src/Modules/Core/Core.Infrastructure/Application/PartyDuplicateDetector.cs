using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Application;

/// <summary>
/// Name-similarity duplicate detection using PostgreSQL trigram similarity.
///
/// <para>
/// The comparison runs in the database against the same <c>normalized_name</c> column that the
/// <c>pg_trgm</c> GIN index already covers, so the score is computed once per pair by PostgreSQL
/// and is reproducible. A pair is stored once, ordered so (A,B) and (B,A) collapse to the same row.
/// </para>
/// <para>
/// Only parties that are not merged are considered: a merged party is already resolved.
/// </para>
/// </summary>
internal sealed class PartyDuplicateDetector(
    CoreDbContext db,
    IClock clock,
    ITenantContext tenant) : IPartyDuplicateDetector
{
    /// <summary>
    /// Minimum trigram similarity for a pair to be recorded. 0.55 catches word-order and
    /// suffix differences ("noor contracting" vs "noor contracting co") while staying far from
    /// unrelated names, which typically score below 0.3.
    /// </summary>
    private const double SimilarityThreshold = 0.55;

    /// <summary>Candidates are capped per scan so one noisy tenant cannot flood the review queue.</summary>
    private const int MaxCandidatesPerScan = 200;

    public async Task<Result<PartyDuplicateScanResult>> ScanAsync(Guid actor, CancellationToken ct = default)
    {
        if (actor == Guid.Empty) return Fail("A valid actor is required.");
        if (!tenant.HasTenant) return Forbidden();

        var pairs = await CollectPairsAsync(onlyPartyId: null, ct: ct).ConfigureAwait(false);
        if (pairs.Count == 0) return Result.Success(new PartyDuplicateScanResult(0, 0, []));

        var created = await PersistAsync(pairs, actor, ct).ConfigureAwait(false);
        return Result.Success(new PartyDuplicateScanResult(pairs.Count, created.Count, created));
    }

    public async Task<Result<IReadOnlyList<PartyDuplicateCandidateSummary>>> DetectForPartyAsync(
        Guid partyId, Guid actor, CancellationToken ct = default)
    {
        if (actor == Guid.Empty) return Result.Failure<IReadOnlyList<PartyDuplicateCandidateSummary>>(
            Error.Validation("core.party_required_fields", "A valid actor is required."));
        if (!tenant.HasTenant) return Result.Failure<IReadOnlyList<PartyDuplicateCandidateSummary>>(
            Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));

        var pairs = await CollectPairsAsync(onlyPartyId: partyId, ct: ct).ConfigureAwait(false);
        if (pairs.Count == 0) return Result.Success<IReadOnlyList<PartyDuplicateCandidateSummary>>([]);

        var created = await PersistAsync(pairs, actor, ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<PartyDuplicateCandidateSummary>>(created);
    }

    /// <summary>
    /// Asks PostgreSQL for every pair whose normalised names are similar. The similarity is computed
    /// by <c>similarity()</c> from pg_trgm, so the score is a real measurement rather than a guess.
    /// </summary>
    private async Task<List<Pair>> CollectPairsAsync(Guid? onlyPartyId, CancellationToken ct)
    {
        var parties = await db.Parties.AsNoTracking()
            .Where(p => p.Status != PartyStatus.Merged)
            .Select(p => new { p.Id, p.NormalizedName })
            .ToListAsync(ct).ConfigureAwait(false);

        if (parties.Count < 2) return [];

        // When detecting for a single party, the comparison still needs the whole tenant as the
        // other side, so the candidate set is filtered after scoring rather than before.
        var ids = parties.Select(p => p.Id).ToList();
        var tenantId = tenant.Current.Value;
        var rows = await db.Database
            .SqlQueryRaw<SimilarPairRow>("""
                SELECT a.id AS primary_id,
                       b.id AS candidate_id,
                       similarity(a.normalized_name, b.normalized_name)::double precision AS score
                FROM core.parties a
                JOIN core.parties b ON a.id < b.id
                WHERE a.tenant_id = {0}
                  AND b.tenant_id = {0}
                  AND a.status <> 'merged'
                  AND b.status <> 'merged'
                  AND a.id = ANY({1})
                  AND b.id = ANY({1})
                  AND similarity(a.normalized_name, b.normalized_name) >= {2}
                ORDER BY similarity(a.normalized_name, b.normalized_name) DESC
                LIMIT {3}
                """, tenantId, ids, SimilarityThreshold, MaxCandidatesPerScan)
            .ToListAsync(ct).ConfigureAwait(false);

        return [.. rows
            .Where(r => onlyPartyId is null || r.PrimaryId == onlyPartyId || r.CandidateId == onlyPartyId)
            .Select(r => new Pair(
                r.PrimaryId.CompareTo(r.CandidateId) < 0 ? r.PrimaryId : r.CandidateId,
                r.PrimaryId.CompareTo(r.CandidateId) < 0 ? r.CandidateId : r.PrimaryId,
                Math.Round((decimal)r.Score * 100m, 2),
                ["similar_name"]))];
    }

    private async Task<List<PartyDuplicateCandidateSummary>> PersistAsync(
        List<Pair> pairs, Guid actor, CancellationToken ct)
    {
        var existing = await db.PartyDuplicateCandidates.AsNoTracking()
            .Select(x => new { x.PrimaryPartyId, x.CandidatePartyId })
            .ToListAsync(ct).ConfigureAwait(false);
        var known = existing.Select(x => (x.PrimaryPartyId, x.CandidatePartyId)).ToHashSet();

        var now = clock.UtcNow.UtcDateTime;
        var created = new List<PartyDuplicateCandidateSummary>();

        foreach (var pair in pairs)
        {
            if (!known.Add((pair.PrimaryId, pair.CandidateId))) continue;

            var candidate = new PartyDuplicateCandidate(
                Guid.CreateVersion7(), tenant.Current, pair.PrimaryId, pair.CandidateId,
                pair.Score, string.Join(',', pair.Reasons))
            {
                CreatedAt = now,
                CreatedBy = actor
            };

            db.PartyDuplicateCandidates.Add(candidate);
            created.Add(new PartyDuplicateCandidateSummary(
                candidate.Id, candidate.PrimaryPartyId, candidate.CandidatePartyId, candidate.Score,
                candidate.ReasonCodes, candidate.Status.ToDbValue(), null, null, candidate.CreatedAt));
        }

        if (created.Count > 0) await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return created;
    }

    private sealed record SimilarPairRow(Guid PrimaryId, Guid CandidateId, double Score);

    private sealed class Pair(Guid primaryId, Guid candidateId, decimal score, List<string> reasons)
    {
        public Guid PrimaryId { get; } = primaryId;
        public Guid CandidateId { get; } = candidateId;
        public decimal Score { get; } = score;
        public List<string> Reasons { get; } = reasons;
    }

    private static Result<PartyDuplicateScanResult> Fail(string message)
        => Result.Failure<PartyDuplicateScanResult>(Error.Validation("core.party_duplicate_scan_invalid", message));

    private static Result<PartyDuplicateScanResult> Forbidden()
        => Result.Failure<PartyDuplicateScanResult>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
}
