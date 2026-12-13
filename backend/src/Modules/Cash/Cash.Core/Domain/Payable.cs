using Construction.Cash.Contracts;
using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// An expected cash outflow (supplier invoice, subcontract payment, payroll commitment).
/// Spec 10 §2: payables feed the outflow side of the 13-week forecast.
/// </summary>
public sealed class Payable
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }

    public string SourceType { get; private set; } = default!;
    public Guid SourceId { get; private set; }
    public int SourceVersion { get; private set; }

    public DateOnly DueDate { get; private set; }
    public decimal AmountBase { get; private set; }
    public string Currency { get; private set; } = default!;

    /// <summary>1 = urgent (≤7 days), 5 = very low (&gt;60 days). Calculated from DueDate on creation.</summary>
    public int Priority { get; private set; }

    public string? PaymentTerms { get; private set; }

    public bool Paid { get; private set; }
    public DateOnly? PaidDate { get; private set; }
    public decimal? PaidAmountBase { get; private set; }

    public string? Notes { get; private set; }

    // Spec 00 §3.2 audit columns
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public Guid UpdatedBy { get; private set; }
    public long RowVersion { get; private set; }

    private Payable() { }

    public static Payable Create(
        Guid tenantId,
        Guid projectId,
        string sourceType,
        Guid sourceId,
        int sourceVersion,
        DateOnly dueDate,
        decimal amountBase,
        string currency,
        Guid createdBy,
        IClock clock,
        string? paymentTerms = null,
        string? notes = null,
        int? priorityOverride = null)
    {
        if (string.IsNullOrWhiteSpace(sourceType))
            throw new DomainRuleViolation(CashErrorCodes.PayableNotFound, "sourceType is required.");
        if (amountBase <= 0)
            throw new DomainRuleViolation("cash.invalid_amount", "Amount must be positive.");

        var priority = priorityOverride ?? CalculatePriority(dueDate, clock);
        if (priority is < 1 or > 5)
            throw new DomainRuleViolation(CashErrorCodes.InvalidPriority, CashErrorCodes.English(CashErrorCodes.InvalidPriority));

        var now = clock.UtcNow;
        return new Payable
        {
            Id = Ids.New(),
            TenantId = tenantId,
            ProjectId = projectId,
            SourceType = sourceType.Trim(),
            SourceId = sourceId,
            SourceVersion = sourceVersion,
            DueDate = dueDate,
            AmountBase = amountBase,
            Currency = currency.Trim().ToUpperInvariant(),
            Priority = priority,
            PaymentTerms = paymentTerms?.Trim(),
            Paid = false,
            Notes = notes?.Trim(),
            CreatedAt = now,
            CreatedBy = createdBy,
            UpdatedAt = now,
            UpdatedBy = createdBy,
            RowVersion = 0
        };
    }

    public void MarkPaid(DateOnly paidDate, decimal paidAmountBase, Guid updatedBy, IClock clock)
    {
        if (Paid)
            throw new DomainRuleViolation(CashErrorCodes.PayableAlreadyPaid, CashErrorCodes.English(CashErrorCodes.PayableAlreadyPaid));

        Paid = true;
        PaidDate = paidDate;
        PaidAmountBase = paidAmountBase;
        UpdatedAt = clock.UtcNow;
        UpdatedBy = updatedBy;
        RowVersion++;
    }

    /// <summary>Priority 1 = urgent (due ≤7 days), 5 = very low (&gt;60 days).</summary>
    public static int CalculatePriority(DateOnly dueDate, IClock clock)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var daysUntilDue = dueDate.DayNumber - today.DayNumber;
        return daysUntilDue switch
        {
            <= 7  => 1,
            <= 14 => 2,
            <= 30 => 3,
            <= 60 => 4,
            _     => 5
        };
    }
}
