namespace Construction.Cash.Contracts.Dtos;

/// <summary>Read model for a cash payable (Spec 10 §2).</summary>
public sealed record PayableDto(
    Guid Id,
    Guid ProjectId,
    string SourceType,
    Guid SourceId,
    int SourceVersion,
    DateOnly DueDate,
    decimal AmountBase,
    string Currency,
    int Priority,
    string? PaymentTerms,
    bool Paid,
    DateOnly? PaidDate,
    decimal? PaidAmountBase,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long RowVersion);

/// <summary>Request to create a payable manually.</summary>
public sealed record CreatePayableRequest(
    Guid ProjectId,
    string SourceType,
    Guid SourceId,
    int SourceVersion,
    DateOnly DueDate,
    decimal AmountBase,
    string Currency,
    int Priority,
    string? PaymentTerms,
    string? Notes);

/// <summary>Request to mark a payable as paid.</summary>
public sealed record MarkPaidRequest(
    DateOnly PaidDate,
    decimal PaidAmountBase);
