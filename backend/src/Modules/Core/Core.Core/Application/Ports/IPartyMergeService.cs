using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

/// <summary>107-C: merge of two parties and the append-only merge_log.</summary>
public interface IPartyMergeService
{
    Task<Result<MergeLogSummary>> MergeAsync(
        Guid fromPartyId, Guid actorId, MergePartyRequest request, DateTimeOffset now,
        CancellationToken ct = default);

    Task<Result<MergeLogSummary>> UndoAsync(
        Guid mergeLogId, Guid actorId, UndoMergeRequest request, DateTimeOffset now,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<MergeLogSummary>>> ListLogAsync(CancellationToken ct = default);
}
