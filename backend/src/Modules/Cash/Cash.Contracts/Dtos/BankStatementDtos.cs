namespace Construction.Cash.Contracts.Dtos;

/// <summary>CSH-212: one imported bank statement line and its match state.</summary>
public sealed record BankStatementLineDto(
    Guid Id,
    Guid StatementId,
    int LineNumber,
    DateOnly TransactionDate,
    string Description,
    string? Reference,
    decimal Amount,
    Guid? MatchedPayableId,
    Guid? MatchedReceivableId,
    string? MatchType,
    DateTimeOffset? MatchedAt,
    Guid? MatchedBy);

/// <summary>
/// CSH-212: imported statement with closing-balance reconciliation fields. The variance is
/// <c>ClosingBalance - (OpeningBalance + NetAmount)</c>; zero means reconciled.
/// </summary>
public sealed record BankStatementDto(
    Guid Id,
    Guid BankAccountId,
    string? StatementReference,
    string? FileName,
    DateOnly StatementDate,
    string Currency,
    decimal OpeningBalance,
    decimal ClosingBalance,
    decimal NetAmount,
    decimal ComputedClosingBalance,
    decimal Variance,
    bool IsReconciled,
    int LineCount,
    Guid ImportedBy,
    DateTimeOffset ImportedAt,
    IReadOnlyList<BankStatementLineDto> Lines);

public sealed record ImportBankStatementRequest(
    Guid BankAccountId,
    DateOnly StatementDate,
    decimal OpeningBalance,
    decimal ClosingBalance,
    string CsvContent,
    string? StatementReference = null,
    string? FileName = null);

public sealed record ManualMatchBankStatementLineRequest(
    Guid? PayableId = null,
    Guid? ReceivableId = null);

public sealed record BankStatementExportFile(
    byte[] Content,
    string ContentType,
    string FileName);
