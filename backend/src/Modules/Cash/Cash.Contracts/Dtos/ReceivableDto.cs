namespace Construction.Cash.Contracts.Dtos;

/// <summary>Read model for a cash receivable (Spec 10 §2).</summary>
public sealed record ReceivableDto(
    Guid Id,
    Guid ProjectId,
    string SourceType,
    Guid SourceId,
    int SourceVersion,
    DateOnly ExpectedDate,
    decimal AmountBase,
    string Currency,
    int ProbabilityPct,
    string Confidence,
    bool Received,
    DateOnly? ReceivedDate,
    decimal? ReceivedAmountBase,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long RowVersion);

/// <summary>Request to create a receivable manually.</summary>
public sealed record CreateReceivableRequest(
    Guid ProjectId,
    string SourceType,
    Guid SourceId,
    int SourceVersion,
    DateOnly ExpectedDate,
    decimal AmountBase,
    string Currency,
    int ProbabilityPct,
    string? Notes);

/// <summary>Request to mark a receivable as received.</summary>
public sealed record MarkReceivedRequest(
    DateOnly ReceivedDate,
    decimal ReceivedAmountBase);
