using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

/// <summary>107-C: duplicate detection (tax_id / name_exact / name_similar / phone / iban) and review.</summary>
public interface IPartyDuplicateService
{
    Task<Result<IReadOnlyList<DuplicateCandidateSummary>>> ListAsync(
        string? status = null, Guid? partyId = null, CancellationToken ct = default);

    Task<Result<DuplicateCandidateSummary>> DismissAsync(
        Guid candidateId, Guid actorId, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>The scan job: records every candidate pair in the active tenant that is not recorded yet.</summary>
    Task<Result<IReadOnlyList<DuplicateCandidateSummary>>> ScanAsync(CancellationToken ct = default);

    /// <summary>Records candidates that involve one party (used right after create, for the soft duplicate warning).</summary>
    Task<Result<IReadOnlyList<DuplicateCandidateSummary>>> DetectForPartyAsync(
        Guid partyId, CancellationToken ct = default);
}
