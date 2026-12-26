using Construction.Cash.Contracts;
using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// CSH-212: an imported bank statement header. The reconciliation fields are calculated from
/// the imported lines and the statement closing balance.
/// </summary>
public sealed class BankStatement
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid BankAccountId { get; private set; }
    public string? StatementReference { get; private set; }
    public string? FileName { get; private set; }
    public DateOnly StatementDate { get; private set; }
    public string Currency { get; private set; } = default!;
    public decimal OpeningBalance { get; private set; }
    public decimal ClosingBalance { get; private set; }
    public decimal NetAmount { get; private set; }
    public decimal ComputedClosingBalance { get; private set; }
    public decimal Variance { get; private set; }
    public bool IsReconciled { get; private set; }
    public int LineCount { get; private set; }
    public Guid ImportedBy { get; private set; }
    public DateTimeOffset ImportedAt { get; private set; }

    private BankStatement() { }

    public static BankStatement Create(
        Guid tenantId,
        Guid bankAccountId,
        string currency,
        DateOnly statementDate,
        decimal openingBalance,
        decimal closingBalance,
        decimal netAmount,
        int lineCount,
        Guid importedBy,
        DateTimeOffset importedAt,
        string? statementReference = null,
        string? fileName = null)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId is required.", nameof(tenantId));
        if (bankAccountId == Guid.Empty) throw new ArgumentException("BankAccountId is required.", nameof(bankAccountId));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new DomainRuleViolation(CashErrorCodes.InvalidCurrency, "A 3-letter currency code is required.");
        ArgumentOutOfRangeException.ThrowIfNegative(lineCount);

        var statement = new BankStatement
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            BankAccountId = bankAccountId,
            StatementReference = Clean(statementReference),
            FileName = Clean(fileName),
            StatementDate = statementDate,
            Currency = currency.Trim().ToUpperInvariant(),
            OpeningBalance = Round(openingBalance),
            ClosingBalance = Round(closingBalance),
            LineCount = lineCount,
            ImportedBy = importedBy,
            ImportedAt = importedAt
        };
        statement.Recalculate(netAmount, lineCount);
        return statement;
    }

    public void Recalculate(decimal netAmount, int lineCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lineCount);
        NetAmount = Round(netAmount);
        ComputedClosingBalance = Round(OpeningBalance + NetAmount);
        Variance = Round(ClosingBalance - ComputedClosingBalance);
        IsReconciled = Variance == 0m;
        LineCount = lineCount;
    }

    private static decimal Round(decimal value) =>
        decimal.Round(value, 4, MidpointRounding.AwayFromZero);

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
