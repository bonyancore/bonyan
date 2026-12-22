namespace Construction.Cash.Contracts.Dtos;

public sealed record BankAccountDto(
    Guid Id,
    string AccountName,
    string BankName,
    string Currency,
    string AccountNumberDisplay,
    string? Branch,
    decimal OpeningBalance,
    DateOnly? OpeningBalanceDate,
    bool IsDefault,
    bool IsActive,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateBankAccountRequest(
    string AccountName,
    string BankName,
    string Currency,
    string AccountNumber,
    string? Iban = null,
    string? Branch = null,
    decimal OpeningBalance = 0m,
    DateOnly? OpeningBalanceDate = null,
    bool IsDefault = false,
    string? Notes = null);

public sealed record UpdateBankAccountRequest(
    string? AccountName = null,
    string? BankName = null,
    string? Branch = null,
    decimal? OpeningBalance = null,
    DateOnly? OpeningBalanceDate = null,
    bool? IsDefault = null,
    string? Notes = null);
