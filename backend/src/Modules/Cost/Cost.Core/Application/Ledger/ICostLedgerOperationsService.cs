using Construction.Cost.Contracts.Ledger;
using Construction.Kernel;

namespace Construction.Cost.Core.Application.Ledger;

/// <summary>
/// CST-202 &amp; CST-205 ledger operations: posting suspense review/replay (BR-CST-26),
/// manual accruals, and single-transaction reversal + reclassification (BR-CST-15).
/// </summary>
public interface ICostLedgerOperationsService
{
    Task<Result<IReadOnlyList<PostingSuspenseDto>>> ListSuspenseAsync(
        Guid projectId,
        Guid? periodId,
        CancellationToken cancellationToken = default);

    Task<Result<PostingResult>> ReplaySuspenseAsync(
        Guid suspenseId,
        ReplaySuspenseRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PostingResult>> CreateManualAccrualAsync(
        ManualAccrualRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<ReclassifyEntryResult>> ReclassifyEntryAsync(
        Guid entryId,
        ReclassifyEntryRequest request,
        CancellationToken cancellationToken = default);
}
