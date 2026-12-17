using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Application;

/// <summary>
/// 107-C duplicate detection. Match types: tax_id, name_exact, name_similar (pg_trgm), phone, iban.
/// A pair is stored once (party_a_id &lt; party_b_id) per match type; already-recorded pairs are never recreated.
/// </summary>
internal sealed class PartyDuplicateService(
    CoreDbContext db,
    ITenantContext tenant) : IPartyDuplicateService
{
    /// <summary>Trigram similarity from which two different names are reported as name_similar.</summary>
    private const double SimilarityThreshold = 0.75;
    private const int MaxPairsPerRun = 500;

    public async Task<Result<IReadOnlyList<DuplicateCandidateSummary>>> ListAsync(
        string? status = null, Guid? partyId = null, CancellationToken ct = default)
    {
        var query = db.PartyDuplicateCandidates.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
        {
            DuplicateCandidateStatus parsed;
            try { parsed = PartyEnumExtensions.ParseDuplicateCandidateStatus(status.Trim().ToLowerInvariant()); }
            catch (ArgumentOutOfRangeException)
            {
                return Result.Failure<IReadOnlyList<DuplicateCandidateSummary>>(
                    Error.Validation("core.party_duplicate_status_invalid", "Unknown duplicate candidate status."));
            }
            query = query.Where(x => x.Status == parsed);
        }
        if (partyId is { } id) query = query.Where(x => x.PartyAId == id || x.PartyBId == id);

        var rows = await query.OrderByDescending(x => x.Score).ToListAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<DuplicateCandidateSummary>>(rows.Select(ToSummary).ToList());
    }

    public async Task<Result<DuplicateCandidateSummary>> DismissAsync(
        Guid candidateId, Guid actorId, DateTimeOffset now, CancellationToken ct = default)
    {
        var candidate = await db.PartyDuplicateCandidates.SingleOrDefaultAsync(x => x.Id == candidateId, ct).ConfigureAwait(false);
        if (candidate is null)
            return Result.Failure<DuplicateCandidateSummary>(
                Error.NotFound("core.party_duplicate_not_found", "Duplicate candidate not found."));
        if (candidate.Status != DuplicateCandidateStatus.Open)
            return Result.Failure<DuplicateCandidateSummary>(
                Error.Conflict("core.party_invalid_transition", "Only an open candidate can be dismissed."));

        candidate.Dismiss(actorId, now);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success(ToSummary(candidate));
    }

    public Task<Result<IReadOnlyList<DuplicateCandidateSummary>>> ScanAsync(CancellationToken ct = default)
        => RunAsync(null, ct);

    public Task<Result<IReadOnlyList<DuplicateCandidateSummary>>> DetectForPartyAsync(
        Guid partyId, CancellationToken ct = default)
        => RunAsync(partyId, ct);

    private async Task<Result<IReadOnlyList<DuplicateCandidateSummary>>> RunAsync(Guid? onlyParty, CancellationToken ct)
    {
        if (!tenant.HasTenant)
            return Result.Failure<IReadOnlyList<DuplicateCandidateSummary>>(
                Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));

        var tenantId = tenant.Current.Value;
        var filter = onlyParty.HasValue;
        var scoped = onlyParty ?? Guid.Empty;

        var rows = await db.Database.SqlQueryRaw<PairRow>("""
            SELECT x.party_a, x.party_b, x.score, x.match_type FROM (
                SELECT i1.party_id AS party_a, i2.party_id AS party_b, 100.00::numeric AS score, 'tax_id' AS match_type
                FROM core.party_identifiers i1
                JOIN core.party_identifiers i2 ON i2.tenant_id = i1.tenant_id
                     AND i2.normalized_value = i1.normalized_value AND i1.party_id < i2.party_id
                WHERE i1.tenant_id = {0}
                  AND i1.id_type IN ('tax_registration','commercial_register','tax_card','vat_registration')
                  AND i2.id_type IN ('tax_registration','commercial_register','tax_card','vat_registration')
                UNION
                SELECT a.id, b.id, 100.00::numeric, 'name_exact'
                FROM core.parties a JOIN core.parties b ON b.tenant_id = a.tenant_id AND a.id < b.id
                WHERE a.tenant_id = {0} AND a.normalized_name = b.normalized_name
                UNION
                SELECT a.id, b.id, round((similarity(a.normalized_name, b.normalized_name) * 100)::numeric, 2), 'name_similar'
                FROM core.parties a JOIN core.parties b ON b.tenant_id = a.tenant_id AND a.id < b.id
                WHERE a.tenant_id = {0} AND a.normalized_name <> b.normalized_name
                  AND similarity(a.normalized_name, b.normalized_name) >= {1}
                UNION
                SELECT c1.party_id, c2.party_id, 90.00::numeric, 'phone'
                FROM core.party_contacts c1
                JOIN core.party_contacts c2 ON c2.tenant_id = c1.tenant_id AND c2.phone = c1.phone AND c1.party_id < c2.party_id
                WHERE c1.tenant_id = {0} AND c1.phone IS NOT NULL AND c1.phone <> '' AND c1.is_active AND c2.is_active
                UNION
                SELECT b1.party_id, b2.party_id, 100.00::numeric, 'iban'
                FROM core.party_bank_accounts b1
                JOIN core.party_bank_accounts b2 ON b2.tenant_id = b1.tenant_id AND b2.iban = b1.iban AND b1.party_id < b2.party_id
                WHERE b1.tenant_id = {0} AND b1.iban IS NOT NULL
            ) x
            JOIN core.parties pa ON pa.id = x.party_a AND pa.status <> 'merged'
            JOIN core.parties pb ON pb.id = x.party_b AND pb.status <> 'merged'
            WHERE ({2} = false OR x.party_a = {3} OR x.party_b = {3})
            ORDER BY x.score DESC
            LIMIT {4}
            """, tenantId, SimilarityThreshold, filter, scoped, MaxPairsPerRun)
            .ToListAsync(ct).ConfigureAwait(false);

        if (rows.Count == 0) return Result.Success<IReadOnlyList<DuplicateCandidateSummary>>([]);

        var known = (await db.PartyDuplicateCandidates.AsNoTracking()
                .Select(x => new { x.PartyAId, x.PartyBId, x.MatchType }).ToListAsync(ct).ConfigureAwait(false))
            .Select(x => (x.PartyAId, x.PartyBId, x.MatchType)).ToHashSet();

        var created = new List<PartyDuplicateCandidate>();
        foreach (var row in rows)
        {
            var type = PartyEnumExtensions.ParseDuplicateMatchType(row.MatchType);
            var candidate = PartyDuplicateCandidate.Create(Guid.CreateVersion7(), tenantId, row.PartyA, row.PartyB, type, row.Score);
            if (!known.Add((candidate.PartyAId, candidate.PartyBId, type))) continue;
            created.Add(candidate);
            db.PartyDuplicateCandidates.Add(candidate);
        }

        if (created.Count > 0) await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<DuplicateCandidateSummary>>(created.Select(ToSummary).ToList());
    }

    private static DuplicateCandidateSummary ToSummary(PartyDuplicateCandidate c) =>
        new(c.Id, c.PartyAId, c.PartyBId, c.MatchType.ToDbValue(), c.Score, c.Status.ToDbValue());

    private sealed class PairRow
    {
        public Guid PartyA { get; set; }
        public Guid PartyB { get; set; }
        public decimal Score { get; set; }
        public string MatchType { get; set; } = "";
    }
}
