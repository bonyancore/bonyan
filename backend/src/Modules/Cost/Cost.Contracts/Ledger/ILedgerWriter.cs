namespace Construction.Cost.Contracts.Ledger;

/// <summary>
/// The single write path into <c>cost.cost_entries</c> (CST-202). It must run inside the caller's
/// transaction — the receipt and its cost must commit together or not at all — and it refuses to run
/// outside one.
/// </summary>
public interface ILedgerWriter
{
    /// <summary>
    /// Posts the drafts for the caller's current transaction. Entries whose posting key already exists
    /// are not written twice; the result reports how many were actually new. When the tenant's
    /// late-posting policy suspends a closed-period posting, the entry is parked in
    /// <c>cost.posting_suspense</c> instead of the ledger.
    /// </summary>
    Task<PostingResult> PostAsync(
        IReadOnlyList<LedgerEntryDraft> entries,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the exact opposite of an existing entry. The database allows one reversal per entry, so
    /// a second attempt fails with <c>cost.entry_already_reversed</c> instead of doubling the correction.
    /// </summary>
    Task<LedgerEntryDto> ReverseAsync(
        Guid entryId,
        string reason,
        string postingKey,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Read side of the ledger: rows, and totals **per measure** (never a grand total, BR-X-02).
/// </summary>
public interface ILedgerReader
{
    Task<LedgerEntryPage> ListAsync(LedgerQuery query, CancellationToken cancellationToken = default);

    Task<LedgerSummary> SummaryAsync(
        Guid projectId,
        Guid? periodId,
        CancellationToken cancellationToken = default);

    Task<decimal> SumMeasureAsync(
        Guid projectId,
        Guid? periodId,
        CostMeasure measure,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// BR-CST-14: the unallocated list. Rows whose entry has no work package or no cost code, grouped
    /// per measure and category. The amounts are already inside the project totals.
    /// </summary>
    Task<LedgerUnallocated> UnallocatedAsync(
        Guid projectId,
        Guid? periodId,
        CancellationToken cancellationToken = default);
}
