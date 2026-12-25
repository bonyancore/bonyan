namespace Construction.Cost.Contracts.Ledger;

/// <summary>
/// One entry a producer asks the ledger to write (CST-202). The producer supplies the source identity
/// and a deterministic <see cref="PostingKey"/>; the writer owns everything else — the period, the
/// base amount, the sign check and the append-only row.
/// </summary>
public sealed record LedgerEntryDraft(
    Guid ProjectId,
    Guid? WorkPackageId,
    Guid? CostCodeId,
    string? CostCategory,
    CostMeasure Measure,
    EntryKind Kind,
    decimal Amount,
    string Currency,
    decimal? FxRate,
    decimal VatAmountBase,
    DateOnly PostingDate,
    string SourceType,
    Guid SourceId,
    Guid? SourceLineId,
    int SourceVersion,
    string PostingKey,
    Guid? GroupId = null,
    string? Reason = null,
    Guid? ReversesEntryId = null);

/// <summary>
/// What a posting attempt actually did: how many entries were new, which rows they are, and whether
/// the tenant's late-posting policy parked the request in suspense instead.
/// </summary>
public sealed record PostingResult(
    int Inserted,
    IReadOnlyList<Guid> EntryIds,
    IReadOnlyList<Guid> SuspenseIds,
    bool IsSuspended);

public sealed record LedgerQuery(
    Guid? ProjectId,
    Guid? WorkPackageId,
    Guid? CostCodeId,
    CostMeasure? Measure,
    Guid? PeriodId,
    DateOnly? From,
    DateOnly? To,
    int Limit,
    string? Cursor,
    IReadOnlySet<Guid>? VisibleProjectIds = null);

public sealed record LedgerEntryDto(
    Guid Id,
    Guid ProjectId,
    Guid? WorkPackageId,
    Guid? CostCodeId,
    string? CostCategory,
    string Measure,
    string EntryKind,
    decimal Amount,
    string Currency,
    decimal FxRate,
    decimal AmountBase,
    decimal VatAmountBase,
    DateOnly PostingDate,
    DateOnly? OriginalPostingDate,
    bool IsLatePosting,
    Guid PeriodId,
    string SourceType,
    Guid SourceId,
    Guid? SourceLineId,
    int SourceVersion,
    string PostingKey,
    Guid? ReversesEntryId,
    Guid? GroupId,
    string? Reason);

/// <summary>
/// A page of ledger rows. <see cref="NextCursor"/> is null on the last page; the cursor is the last
/// row's id, so a caller never re-reads a row it has already seen.
/// </summary>
public sealed record LedgerEntryPage(IReadOnlyList<LedgerEntryDto> Items, string? NextCursor);

/// <summary>
/// One measure's figure. The summary returns a row per measure and a row per category: there is
/// deliberately no property that adds them up.
/// </summary>
public sealed record LedgerMeasureRow(string Measure, decimal AmountBase, int EntryCount);

public sealed record LedgerCategoryRow(string? Category, string Measure, decimal AmountBase, int EntryCount);

/// <summary>
/// One line of the unallocated report (BR-CST-14): entries whose source line had no work package or
/// no cost code. They count in project totals but never in work package roll-ups or earned value.
/// </summary>
public sealed record LedgerUnallocatedRow(string? CostCategory, string Measure, decimal AmountBase, int EntryCount);

public sealed record LedgerUnallocated(
    Guid ProjectId,
    Guid? PeriodId,
    IReadOnlyList<LedgerUnallocatedRow> Rows);

public sealed record LedgerSummary(
    Guid ProjectId,
    Guid? PeriodId,
    string Currency,
    IReadOnlyList<LedgerMeasureRow> ByMeasure,
    IReadOnlyList<LedgerCategoryRow> ByCategory,
    decimal OpenCommitment,
    decimal AccruedNotPaid);
