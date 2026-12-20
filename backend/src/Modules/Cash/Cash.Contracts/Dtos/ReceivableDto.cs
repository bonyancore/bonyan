namespace Construction.Cash.Contracts.Dtos;

/// <summary>Read model for a cash receivable (Spec 10 §2).</summary>
public sealed record ReceivableDto(
    Guid Id,
    Guid ProjectId,
    string SourceType,
    Guid SourceId,
    int SourceVersion,
    Guid? SourceParentId,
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
    string? Notes,
    Guid? SourceParentId = null);

/// <summary>Request to record a full or partial receipt against a receivable.</summary>
public sealed record MarkReceivedRequest(
    DateOnly ReceivedDate,
    decimal ReceivedAmountBase,
    string? Notes = null);

/// <summary>G16: one collection entry recorded against a receivable.</summary>
public sealed record ReceivableReceiptDto(
    Guid Id,
    Guid ReceivableId,
    DateOnly ReceivedDate,
    decimal AmountBase,
    Guid ActorId,
    string? Notes,
    DateTimeOffset OccurredAt);
