namespace Construction.Cash.Contracts.Dtos;

public sealed record PayrollPlanDto(
    Guid Id,
    Guid? ProjectId,
    string Category,
    string Label,
    DateOnly PayDate,
    decimal Amount,
    string Currency,
    int? Headcount,
    string Status,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreatePayrollPlanRequest(
    string Category,
    string Label,
    DateOnly PayDate,
    decimal Amount,
    string Currency,
    Guid? ProjectId = null,
    int? Headcount = null,
    string? Notes = null);

public sealed record UpdatePayrollPlanRequest(
    string? Label = null,
    DateOnly? PayDate = null,
    decimal? Amount = null,
    int? Headcount = null,
    string? Notes = null);
