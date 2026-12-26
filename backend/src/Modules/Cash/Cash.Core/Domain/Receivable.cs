using Construction.Cash.Contracts;
using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// An expected cash inflow (payment certificate, retention release, variation order).
/// Spec 10 §2: probability-scored receivables feed the 13-week forecast.
/// </summary>
public sealed class Receivable
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }

    public string SourceType { get; private set; } = default!;
    public Guid SourceId { get; private set; }
    public int SourceVersion { get; private set; }

    /// <summary>G16: optional parent record for drill-through (for example the contract id).</summary>
    public Guid? SourceParentId { get; private set; }

    public DateOnly ExpectedDate { get; private set; }
    public decimal AmountBase { get; private set; }
    public string Currency { get; private set; } = default!;

    /// <summary>0–100 probability of receipt on the expected date.</summary>
    public int ProbabilityPct { get; private set; }

    /// <summary>Notion enum: high (≥80 %), medium (50–79 %), low (&lt;50 %).</summary>
    public string Confidence { get; private set; } = default!;

    public bool Received { get; private set; }
    public DateOnly? ReceivedDate { get; private set; }
    public decimal? ReceivedAmountBase { get; private set; }

    /// <summary>CSH-207: a receivable is written off only after an approved write-off request.</summary>
    public bool WrittenOff { get; private set; }
    public DateOnly? WrittenOffDate { get; private set; }
    public decimal? WrittenOffAmountBase { get; private set; }
    public string? WriteOffReason { get; private set; }

    public string? Notes { get; private set; }

    // Spec 00 §3.2 audit columns
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public Guid UpdatedBy { get; private set; }
    public long RowVersion { get; private set; }

    private Receivable() { }

    /// <summary>Factory: creates a new receivable from an external event or manual entry.</summary>
    public static Receivable Create(
        Guid tenantId,
        Guid projectId,
        string sourceType,
        Guid sourceId,
        int sourceVersion,
        DateOnly expectedDate,
        decimal amountBase,
        string currency,
        int probabilityPct,
        Guid createdBy,
        IClock clock,
        string? notes = null,
        Guid? sourceParentId = null)
    {
        if (string.IsNullOrWhiteSpace(sourceType))
            throw new DomainRuleViolation(CashErrorCodes.ReceivableNotFound, "sourceType is required.");
        if (probabilityPct is < 0 or > 100)
            throw new DomainRuleViolation(CashErrorCodes.InvalidProbability, CashErrorCodes.English(CashErrorCodes.InvalidProbability));
        if (amountBase <= 0)
            throw new DomainRuleViolation("cash.invalid_amount", "Amount must be positive.");

        var now = clock.UtcNow;
        return new Receivable
        {
            Id = Ids.New(),
            TenantId = tenantId,
            ProjectId = projectId,
            SourceType = sourceType.Trim(),
            SourceId = sourceId,
            SourceVersion = sourceVersion,
            SourceParentId = sourceParentId,
            ExpectedDate = expectedDate,
            AmountBase = amountBase,
            Currency = currency.Trim().ToUpperInvariant(),
            ProbabilityPct = probabilityPct,
            Confidence = ClassifyConfidence(probabilityPct),
            Received = false,
            Notes = notes?.Trim(),
            CreatedAt = now,
            CreatedBy = createdBy,
            UpdatedAt = now,
            UpdatedBy = createdBy,
            RowVersion = 0
        };
    }

    public void MarkReceived(DateOnly receivedDate, decimal receivedAmountBase, Guid updatedBy, IClock clock)
    {
        if (Received)
            throw new DomainRuleViolation(CashErrorCodes.ReceivableAlreadyReceived, CashErrorCodes.English(CashErrorCodes.ReceivableAlreadyReceived));

        Received = true;
        ReceivedDate = receivedDate;
        ReceivedAmountBase = receivedAmountBase;
        UpdatedAt = clock.UtcNow;
        UpdatedBy = updatedBy;
        RowVersion++;
    }

    /// <summary>
    /// G16: records a full or partial collection. The receivable becomes received only when the
    /// total collected amount reaches the expected amount.
    /// </summary>
    public void RecordReceipt(DateOnly receivedDate, decimal receivedAmountBase, Guid updatedBy, IClock clock)
    {
        if (Received)
            throw new DomainRuleViolation(CashErrorCodes.ReceivableAlreadyReceived, CashErrorCodes.English(CashErrorCodes.ReceivableAlreadyReceived));
        if (receivedAmountBase <= 0m)
            throw new DomainRuleViolation(CashErrorCodes.InvalidReceiptAmount, CashErrorCodes.English(CashErrorCodes.InvalidReceiptAmount));

        var collected = ReceivedAmountBase ?? 0m;
        var outstanding = AmountBase - collected;
        if (receivedAmountBase > outstanding)
            throw new DomainRuleViolation(CashErrorCodes.ReceiptExceedsOutstanding, CashErrorCodes.English(CashErrorCodes.ReceiptExceedsOutstanding));

        var total = collected + receivedAmountBase;
        ReceivedAmountBase = total;
        ReceivedDate = receivedDate;
        Received = total >= AmountBase;
        UpdatedAt = clock.UtcNow;
        UpdatedBy = updatedBy;
        RowVersion++;
    }

    /// <summary>CSH-207: applies an approved expected-date override and returns the previous date.</summary>
    public DateOnly OverrideExpectedDate(DateOnly newExpectedDate, Guid updatedBy, DateTimeOffset now)
    {
        if (Received)
            throw new DomainRuleViolation(CashErrorCodes.ReceivableAlreadyReceived, CashErrorCodes.English(CashErrorCodes.ReceivableAlreadyReceived));
        if (WrittenOff)
            throw new DomainRuleViolation(CashErrorCodes.ReceivableAlreadyWrittenOff, CashErrorCodes.English(CashErrorCodes.ReceivableAlreadyWrittenOff));
        if (newExpectedDate == ExpectedDate)
            throw new DomainRuleViolation(
                CashErrorCodes.ReceivableOverrideDateUnchanged,
                CashErrorCodes.English(CashErrorCodes.ReceivableOverrideDateUnchanged));

        var previous = ExpectedDate;
        ExpectedDate = newExpectedDate;
        UpdatedAt = now;
        UpdatedBy = updatedBy;
        RowVersion++;
        return previous;
    }

    /// <summary>CSH-207: applies a write-off only after the shared approval workflow approves it.</summary>
    public void ApplyWriteOff(DateOnly writtenOffDate, decimal amountBase, string reason, Guid updatedBy, DateTimeOffset now)
    {
        if (WrittenOff)
            throw new DomainRuleViolation(CashErrorCodes.ReceivableWriteOffAlreadyExecuted, CashErrorCodes.English(CashErrorCodes.ReceivableWriteOffAlreadyExecuted));
        if (Received)
            throw new DomainRuleViolation(CashErrorCodes.ReceivableAlreadyReceived, CashErrorCodes.English(CashErrorCodes.ReceivableAlreadyReceived));
        if (amountBase <= 0m)
            throw new DomainRuleViolation(CashErrorCodes.ReceivableWriteOffInvalidAmount, CashErrorCodes.English(CashErrorCodes.ReceivableWriteOffInvalidAmount));

        var outstanding = AmountBase - (ReceivedAmountBase ?? 0m);
        if (amountBase > outstanding)
            throw new DomainRuleViolation(CashErrorCodes.ReceivableWriteOffExceedsOutstanding, CashErrorCodes.English(CashErrorCodes.ReceivableWriteOffExceedsOutstanding));
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation(CashErrorCodes.ReceivableWriteOffReasonRequired, CashErrorCodes.English(CashErrorCodes.ReceivableWriteOffReasonRequired));

        WrittenOff = true;
        WrittenOffDate = writtenOffDate;
        WrittenOffAmountBase = amountBase;
        WriteOffReason = reason.Trim();
        UpdatedAt = now;
        UpdatedBy = updatedBy;
        RowVersion++;
    }

    public void UpdateProbability(int newProbabilityPct, Guid updatedBy, IClock clock)
    {
        if (newProbabilityPct is < 0 or > 100)
            throw new DomainRuleViolation(CashErrorCodes.InvalidProbability, CashErrorCodes.English(CashErrorCodes.InvalidProbability));

        ProbabilityPct = newProbabilityPct;
        Confidence = ClassifyConfidence(newProbabilityPct);
        UpdatedAt = clock.UtcNow;
        UpdatedBy = updatedBy;
        RowVersion++;
    }

    public static string ClassifyConfidence(int probabilityPct) => probabilityPct switch
    {
        >= 80 => "high",
        >= 50 => "medium",
        _     => "low"
    };
}
