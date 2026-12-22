namespace Construction.Cash.Contracts.Dtos;

public sealed record CommitmentDto(
    Guid Id,
    Guid ProjectId,
    string SourceType,
    Guid? SourceId,
    string? ReferenceNumber,
    string CounterpartyName,
    Guid? CounterpartyPartyId,
    decimal OriginalAmount,
    decimal RemainingAmount,
    string Currency,
    DateOnly ExpectedDate,
    string Status,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateCommitmentRequest(
    Guid ProjectId,
    string CounterpartyName,
    decimal Amount,
    string Currency,
    DateOnly ExpectedDate,
    string? ReferenceNumber = null,
    Guid? CounterpartyPartyId = null,
    string? SourceType = null,
    Guid? SourceId = null,
    string? Notes = null);

public sealed record SettleCommitmentRequest(
    decimal Amount,
    string? Notes = null);
