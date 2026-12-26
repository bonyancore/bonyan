namespace Construction.Cash.Contracts.Dtos;

/// <summary>CSH-207: history entry for a receivable expected-date override.</summary>
public sealed record ReceivableDateOverrideDto(
    Guid Id,
    Guid ProjectId,
    Guid ReceivableId,
    DateOnly OldExpectedDate,
    DateOnly NewExpectedDate,
    string Reason,
    Guid ActorId,
    DateTimeOffset CreatedAt);

public sealed record CreateReceivableDateOverrideRequest(
    DateOnly NewExpectedDate,
    string Reason);

/// <summary>CSH-207: one collection follow-up entry for a receivable.</summary>
public sealed record ReceivableFollowUpDto(
    Guid Id,
    Guid ProjectId,
    Guid ReceivableId,
    string Status,
    string? Notes,
    DateOnly? NextFollowUpDate,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    Guid UpdatedBy,
    DateTimeOffset UpdatedAt,
    long RowVersion);

public sealed record CreateReceivableFollowUpRequest(
    string? Status = null,
    string? Notes = null,
    DateOnly? NextFollowUpDate = null);

public sealed record UpdateReceivableFollowUpRequest(
    string? Status = null,
    string? Notes = null,
    DateOnly? NextFollowUpDate = null,
    bool ClearNextFollowUpDate = false);

/// <summary>CSH-207: write-off request gated by the shared approval workflow.</summary>
public sealed record ReceivableWriteOffDto(
    Guid Id,
    Guid ProjectId,
    Guid ReceivableId,
    decimal AmountBase,
    string Currency,
    string Reason,
    string Status,
    Guid? ApprovalInstanceId,
    Guid RequestedBy,
    DateTimeOffset RequestedAt,
    Guid? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? DecisionComment,
    Guid? ExecutedBy,
    DateTimeOffset? ExecutedAt);

public sealed record CreateReceivableWriteOffRequest(
    decimal? AmountBase,
    string Reason,
    string? Context = null);
