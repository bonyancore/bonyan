namespace Construction.Cost.Core.Application;

/// <summary>
/// Resolves the owning project ID for Cost resources addressed by resource ID so API endpoints
/// can enforce <c>IProjectContext</c> membership checks without loading full aggregates.
/// Returns <c>null</c> when the record does not exist or belongs to another tenant (RLS-filtered).
/// </summary>
public interface ICostProjectScopeReader
{
    Task<Guid?> GetBudgetProjectIdAsync(Guid budgetId, CancellationToken cancellationToken = default);
    Task<Guid?> GetPeriodProjectIdAsync(Guid periodId, CancellationToken cancellationToken = default);
    Task<Guid?> GetEarnedValueSnapshotProjectIdAsync(Guid snapshotId, CancellationToken cancellationToken = default);
    Task<Guid?> GetLedgerEntryProjectIdAsync(Guid entryId, CancellationToken cancellationToken = default);
    Task<Guid?> GetPostingSuspenseProjectIdAsync(Guid suspenseId, CancellationToken cancellationToken = default);
}
