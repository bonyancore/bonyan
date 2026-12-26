using Construction.Cash.Contracts;
using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// CSH-212: one imported bank statement line. A line can match one executed payable
/// (negative amount) or one executed receivable (positive amount), but never both.
/// </summary>
public sealed class BankStatementLine
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid StatementId { get; private set; }
    public int LineNumber { get; private set; }
    public DateOnly TransactionDate { get; private set; }
    public string Description { get; private set; } = default!;
    public string? Reference { get; private set; }
    public decimal Amount { get; private set; }
    public Guid? MatchedPayableId { get; private set; }
    public Guid? MatchedReceivableId { get; private set; }
    public string? MatchType { get; private set; }
    public DateTimeOffset? MatchedAt { get; private set; }
    public Guid? MatchedBy { get; private set; }

    public bool IsMatched => MatchedPayableId.HasValue || MatchedReceivableId.HasValue;

    private BankStatementLine() { }

    public static BankStatementLine Create(
        Guid tenantId,
        Guid statementId,
        int lineNumber,
        DateOnly transactionDate,
        string description,
        string? reference,
        decimal amount)
    {
        if (statementId == Guid.Empty) throw new ArgumentException("StatementId is required.", nameof(statementId));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(lineNumber);
        if (string.IsNullOrWhiteSpace(description))
            throw new DomainRuleViolation(CashErrorCodes.BankStatementInvalidCsv, "Each statement line requires a description.");
        if (amount == 0m) throw new DomainRuleViolation(CashErrorCodes.BankStatementInvalidCsv, "Statement line amount cannot be zero.");

        return new BankStatementLine
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            StatementId = statementId,
            LineNumber = lineNumber,
            TransactionDate = transactionDate,
            Description = description.Trim(),
            Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(),
            Amount = decimal.Round(amount, 4, MidpointRounding.AwayFromZero)
        };
    }

    public void AutoMatchPayable(Guid payableId, Guid actorId, DateTimeOffset now)
    {
        EnsureUnmatched();
        if (payableId == Guid.Empty || Amount >= 0m)
            throw new DomainRuleViolation(CashErrorCodes.BankStatementInvalidMatch, "A payable can only match an outgoing statement line.");
        MatchedPayableId = payableId;
        SetMatched(BankStatementMatchTypes.Auto, actorId, now);
    }

    public void AutoMatchReceivable(Guid receivableId, Guid actorId, DateTimeOffset now)
    {
        EnsureUnmatched();
        if (receivableId == Guid.Empty || Amount <= 0m)
            throw new DomainRuleViolation(CashErrorCodes.BankStatementInvalidMatch, "A receivable can only match an incoming statement line.");
        MatchedReceivableId = receivableId;
        SetMatched(BankStatementMatchTypes.Auto, actorId, now);
    }

    public void ManualMatch(Guid? payableId, Guid? receivableId, Guid actorId, DateTimeOffset now)
    {
        EnsureUnmatched();
        if ((payableId.HasValue ? 1 : 0) + (receivableId.HasValue ? 1 : 0) != 1)
            throw new DomainRuleViolation(CashErrorCodes.BankStatementInvalidMatch, CashErrorCodes.English(CashErrorCodes.BankStatementInvalidMatch));

        if (payableId.HasValue)
        {
            if (payableId == Guid.Empty || Amount >= 0m)
                throw new DomainRuleViolation(CashErrorCodes.BankStatementInvalidMatch, "A payable can only match an outgoing statement line.");
            MatchedPayableId = payableId;
        }
        else
        {
            if (receivableId == Guid.Empty || Amount <= 0m)
                throw new DomainRuleViolation(CashErrorCodes.BankStatementInvalidMatch, "A receivable can only match an incoming statement line.");
            MatchedReceivableId = receivableId;
        }

        SetMatched(BankStatementMatchTypes.Manual, actorId, now);
    }

    private void EnsureUnmatched()
    {
        if (IsMatched)
            throw new DomainRuleViolation(
                CashErrorCodes.BankStatementLineAlreadyMatched,
                CashErrorCodes.English(CashErrorCodes.BankStatementLineAlreadyMatched));
    }

    private void SetMatched(string matchType, Guid actorId, DateTimeOffset now)
    {
        MatchType = matchType;
        MatchedAt = now;
        MatchedBy = actorId;
    }
}
