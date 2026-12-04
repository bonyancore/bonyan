using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

/// <summary>
/// Name-similarity duplicate detection.
///
/// <para>
/// Identifier and bank-account duplicates cannot be detected here because the schema already
/// rejects them with unique constraints, so a repeated value never reaches the database. What can
/// legitimately repeat is a similar name: "Al Noor Contracting" and "Al Noor Contracting Co."
/// are two rows that a human would merge. Similarity is measured with PostgreSQL trigram
/// similarity over the already-normalised name, which is deterministic for a given pair.
/// </para>
/// </summary>
public interface IPartyDuplicateDetector
{
    /// <summary>
    /// Scans the tenant for parties whose normalised names are similar above the configured
    /// threshold and records any pair not already recorded. Returns what this run created.
    /// </summary>
    Task<Result<PartyDuplicateScanResult>> ScanAsync(Guid actor, CancellationToken ct = default);

    /// <summary>
    /// Records candidates for one party against the rest of the tenant, so detection can run
    /// right after a party is created instead of depending on a schedule.
    /// </summary>
    Task<Result<IReadOnlyList<PartyDuplicateCandidateSummary>>> DetectForPartyAsync(
        Guid partyId, Guid actor, CancellationToken ct = default);
}
