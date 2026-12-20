namespace Construction.Cash.Contracts.Dtos;

public sealed record PlannedCashItemDto(
    Guid Id,
    Guid? ProjectId,
    string Direction,
    string Category,
    string Label,
    DateOnly ExpectedDate,
    decimal Amount,
    string Currency,
    string Confidence,
    string Status,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreatePlannedCashItemRequest(
    string Direction,
    string Category,
    string Label,
    DateOnly ExpectedDate,
    decimal Amount,
    string Currency,
    string Confidence = "expected",
    Guid? ProjectId = null,
    string? Notes = null);

public sealed record UpdatePlannedCashItemRequest(
    string? Label = null,
    DateOnly? ExpectedDate = null,
    decimal? Amount = null,
    string? Confidence = null,
    string? Notes = null);
