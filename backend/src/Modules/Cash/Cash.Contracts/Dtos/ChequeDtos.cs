namespace Construction.Cash.Contracts.Dtos;

public sealed record ChequeDto(
    Guid Id,
    Guid? ProjectId,
    Guid? BankAccountId,
    string Direction,
    string ChequeNumber,
    string BankName,
    string CounterpartyName,
    Guid? CounterpartyPartyId,
    decimal Amount,
    string Currency,
    DateOnly IssueDate,
    DateOnly DueDate,
    string Status,
    DateOnly? StatusDate,
    string? SourceType,
    Guid? SourceId,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateChequeRequest(
    string Direction,
    string ChequeNumber,
    string BankName,
    string CounterpartyName,
    decimal Amount,
    string Currency,
    DateOnly IssueDate,
    DateOnly DueDate,
    Guid? ProjectId = null,
    Guid? BankAccountId = null,
    Guid? CounterpartyPartyId = null,
    string? SourceType = null,
    Guid? SourceId = null,
    string? Notes = null);

public sealed record ChequeTransitionRequest(
    DateOnly? EffectiveDate = null,
    string? Notes = null);
