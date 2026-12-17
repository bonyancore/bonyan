namespace Construction.Cost.Contracts.Ledger;

public sealed record PostingSuspenseDto(
    Guid Id,
    Guid ProjectId,
    Guid? PeriodId,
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
    string? Reason,
    DateTimeOffset CreatedAt);

public sealed record ReplaySuspenseRequest(
    string Mode = "roll_forward",
    Guid? TargetPeriodId = null);

public sealed record ManualAccrualRequest(
    Guid ProjectId,
    Guid? WorkPackageId,
    Guid? CostCodeId,
    decimal Amount,
    string Currency,
    decimal? FxRate,
    DateOnly PostingDate,
    string Reason,
    string? PostingKey = null);

public sealed record ReclassifyEntryRequest(
    Guid? TargetWorkPackageId,
    Guid? TargetCostCodeId,
    string Reason);

public sealed record ReclassifyEntryResult(
    LedgerEntryDto ReversalEntry,
    IReadOnlyList<Guid> ReclassifiedEntryIds);
