using Construction.Cash.Contracts;
using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// An expected cash outflow (supplier invoice, subcontract payment, payroll commitment).
/// Spec 10 §2 / §6.3: payables feed the outflow side of the 13-week forecast,
/// support planned/proposed pay dates, and are excluded from the forecast while disputed.
/// </summary>
public sealed class Payable
{
    public const int DefaultPriority = 3;

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }

    public string SourceType { get; private set; } = default!;
    public Guid SourceId { get; private set; }
    public int SourceVersion { get; private set; }

    public DateOnly DueDate { get; private set; }
    public decimal AmountBase { get; private set; }
    public string Currency { get; private set; } = default!;

    /// <summary>1 = critical, 2 = high, 3 = normal, 4 = low (Spec 10 §4.2 / BR-CSH-19).</summary>
    public int Priority { get; private set; }

    public string? PaymentTerms { get; private set; }

    public string Status { get; private set; } = PayableStatuses.Matched;
    public string? PreviousStatus { get; private set; }
    public string? DisputedReason { get; private set; }
    public DateOnly? PlannedPayDate { get; private set; }
    public DateOnly? ProposedPayDate { get; private set; }
    public string? ProposedPayReason { get; private set; }
    public string? PlannedPayReason { get; private set; }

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
        if (priority is < 1 or > 4)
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
            Status = PayableStatuses.Matched,
            Paid = false,
            Notes = notes?.Trim(),
            CreatedAt = now,
            CreatedBy = createdBy,
            UpdatedAt = now,
            UpdatedBy = createdBy,
            RowVersion = 0
        };
    }

    /// <summary>Refreshes the payable from a posted supplier invoice (carries the real DueDate).</summary>
    public void ApplyPosted(
        DateOnly dueDate,
        decimal amountBase,
        string currency,
        string? notes,
        Guid updatedBy,
        IClock clock)
    {
        if (amountBase <= 0)
            throw new DomainRuleViolation("cash.invalid_amount", "Amount must be positive.");

        DueDate = dueDate;
        AmountBase = amountBase;
        Currency = currency.Trim().ToUpperInvariant();
        Notes = notes?.Trim();
        if (!Paid && Status != PayableStatuses.Disputed)
        {
            Status = PayableStatuses.Matched;
        }

        Touch(updatedBy, clock);
    }

    /// <summary>Spec BR-CSH-21: a disputed invoice freezes its payable and removes it from the forecast.</summary>
    public bool MarkDisputed(string reason, Guid updatedBy, IClock clock)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation(CashErrorCodes.DisputeReasonRequired, CashErrorCodes.English(CashErrorCodes.DisputeReasonRequired));
        if (Paid)
            throw new DomainRuleViolation(CashErrorCodes.PayableNotOpen, CashErrorCodes.English(CashErrorCodes.PayableNotOpen));
        if (Status == PayableStatuses.Disputed)
        {
            return false;
        }

        PreviousStatus = Status;
        Status = PayableStatuses.Disputed;
        DisputedReason = reason.Trim();
        Touch(updatedBy, clock);
        return true;
    }

    /// <summary>Spec BR-CSH-21: a later matched event restores a disputed payable.</summary>
    public bool RestoreFromDispute(Guid updatedBy, IClock clock)
    {
        if (Status != PayableStatuses.Disputed)
        {
            return false;
        }

        Status = string.IsNullOrWhiteSpace(PreviousStatus) ? PayableStatuses.Matched : PreviousStatus!;
        PreviousStatus = null;
        DisputedReason = null;
        Touch(updatedBy, clock);
        return true;
    }

    /// <summary>Procurement-officer proposal: priority is visible, pay date is only proposed (BR-CSH-19).</summary>
    public bool ProposePlan(
        int? priority,
        DateOnly? proposedPayDate,
        string? reason,
        Guid updatedBy,
        IClock clock)
    {
        EnsureOpen();

        var changed = false;
        if (priority.HasValue)
        {
            ValidatePriority(priority.Value);
            if (Priority != priority.Value)
            {
                Priority = priority.Value;
                changed = true;
            }
        }

        if (proposedPayDate.HasValue)
        {
            ValidatePlannedDate(proposedPayDate.Value, reason, clock);
            ProposedPayDate = proposedPayDate;
            ProposedPayReason = Clean(reason);
            changed = true;
        }

        if (changed)
        {
            Touch(updatedBy, clock);
        }

        return changed;
    }

    /// <summary>Finance planning/confirmation: effective priority and planned pay date (BR-CSH-18/19).</summary>
    public bool Plan(
        int? priority,
        DateOnly? plannedPayDate,
        string? reason,
        bool confirm,
        Guid updatedBy,
        IClock clock)
    {
        EnsureOpen();

        var changed = false;
        if (priority.HasValue)
        {
            ValidatePriority(priority.Value);
            if (Priority != priority.Value)
            {
                Priority = priority.Value;
                changed = true;
            }
        }

        var effectiveDate = plannedPayDate;
        var effectiveReason = reason;
        if (confirm && ProposedPayDate.HasValue)
        {
            effectiveDate ??= ProposedPayDate;
            if (string.IsNullOrWhiteSpace(effectiveReason))
            {
                effectiveReason = ProposedPayReason;
            }
        }

        if (effectiveDate.HasValue)
        {
            ValidatePlannedDate(effectiveDate.Value, effectiveReason, clock);
            PlannedPayDate = effectiveDate;
            PlannedPayReason = Clean(effectiveReason);
            changed = true;
        }

        if (confirm && ProposedPayDate.HasValue)
        {
            ProposedPayDate = null;
            ProposedPayReason = null;
            changed = true;
        }

        if (changed)
        {
            Touch(updatedBy, clock);
        }

        return changed;
    }

    /// <summary>Finance rejects a procurement proposal; procurement may propose again (BR-CSH-19).</summary>
    public bool RejectProposal(Guid updatedBy, IClock clock)
    {
        EnsureOpen();
        if (!ProposedPayDate.HasValue)
            throw new DomainRuleViolation(CashErrorCodes.NoProposedPlan, CashErrorCodes.English(CashErrorCodes.NoProposedPlan));

        ProposedPayDate = null;
        ProposedPayReason = null;
        Touch(updatedBy, clock);
        return true;
    }

    public void MarkPaid(DateOnly paidDate, decimal paidAmountBase, Guid updatedBy, IClock clock)
    {
        if (Paid)
            throw new DomainRuleViolation(CashErrorCodes.PayableAlreadyPaid, CashErrorCodes.English(CashErrorCodes.PayableAlreadyPaid));
        if (Status == PayableStatuses.Disputed)
            throw new DomainRuleViolation(CashErrorCodes.PayableDisputed, CashErrorCodes.English(CashErrorCodes.PayableDisputed));

        Paid = true;
        PaidDate = paidDate;
        PaidAmountBase = paidAmountBase;
        Status = PayableStatuses.Paid;
        Touch(updatedBy, clock);
    }

    /// <summary>
    /// Records an executed payment allocation against this payable, accumulating
    /// <see cref="PaidAmountBase"/> and transitioning between <see cref="PayableStatuses.PartlyPaid"/>
    /// and <see cref="PayableStatuses.Paid"/>.
    /// </summary>
    public void RecordPayment(decimal cashAmount, DateOnly paidDate, Guid updatedBy, IClock clock)
    {
        if (cashAmount <= 0m)
            throw new DomainRuleViolation("cash.invalid_amount", "Payment amount must be positive.");
        if (Status == PayableStatuses.Disputed)
            throw new DomainRuleViolation(CashErrorCodes.PayableDisputed, CashErrorCodes.English(CashErrorCodes.PayableDisputed));
        if (Status == PayableStatuses.Cancelled)
            throw new DomainRuleViolation(CashErrorCodes.PayableNotOpen, CashErrorCodes.English(CashErrorCodes.PayableNotOpen));

        var accumulated = decimal.Round((PaidAmountBase ?? 0m) + cashAmount, 4, MidpointRounding.AwayFromZero);
        PaidAmountBase = accumulated;
        PaidDate = paidDate;
        if (accumulated >= AmountBase)
        {
            Paid = true;
            Status = PayableStatuses.Paid;
        }
        else
        {
            Paid = false;
            Status = PayableStatuses.PartlyPaid;
        }

        Touch(updatedBy, clock);
    }

    /// <summary>
    /// Reverses an executed payment allocation against this payable, restoring
    /// <see cref="PayableStatuses.PartlyPaid"/> or <see cref="PayableStatuses.Scheduled"/>/<see cref="PayableStatuses.Matched"/>.
    /// </summary>
    public void ReversePayment(decimal cashAmount, Guid updatedBy, IClock clock)
    {
        if (cashAmount <= 0m)
            throw new DomainRuleViolation("cash.invalid_amount", "Reversal amount must be positive.");

        var remaining = decimal.Round(Math.Max(0m, (PaidAmountBase ?? 0m) - cashAmount), 4, MidpointRounding.AwayFromZero);
        if (remaining <= 0m)
        {
            PaidAmountBase = null;
            PaidDate = null;
            Paid = false;
            if (Status != PayableStatuses.Disputed && Status != PayableStatuses.Cancelled)
            {
                Status = PlannedPayDate.HasValue ? PayableStatuses.Scheduled : PayableStatuses.Matched;
            }
        }
        else
        {
            PaidAmountBase = remaining;
            Paid = remaining >= AmountBase;
            if (Status != PayableStatuses.Disputed && Status != PayableStatuses.Cancelled)
            {
                Status = Paid ? PayableStatuses.Paid : PayableStatuses.PartlyPaid;
            }
        }

        Touch(updatedBy, clock);
    }

    /// <summary>Priority 1 = urgent, 2 = high, 3 = normal, 4 = low (Spec 10 §4.2).</summary>
    public static int CalculatePriority(DateOnly dueDate, IClock clock)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var daysUntilDue = dueDate.DayNumber - today.DayNumber;
        return daysUntilDue switch
        {
            <= 7  => 1,
            <= 14 => 2,
            <= 60 => 3,
            _     => 4
        };
    }

    private void EnsureOpen()
    {
        if (Paid)
            throw new DomainRuleViolation(CashErrorCodes.PayableAlreadyPaid, CashErrorCodes.English(CashErrorCodes.PayableAlreadyPaid));
        if (Status == PayableStatuses.Disputed)
            throw new DomainRuleViolation(CashErrorCodes.PayableDisputed, CashErrorCodes.English(CashErrorCodes.PayableDisputed));
    }

    private static void ValidatePriority(int priority)
    {
        if (priority is < 1 or > 4)
            throw new DomainRuleViolation(CashErrorCodes.InvalidPriority, CashErrorCodes.English(CashErrorCodes.InvalidPriority));
    }

    private void ValidatePlannedDate(DateOnly date, string? reason, IClock clock)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        if (date < today)
            throw new DomainRuleViolation(CashErrorCodes.PlannedDateInPast, CashErrorCodes.English(CashErrorCodes.PlannedDateInPast));
        if (date > DueDate && string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation(CashErrorCodes.PlannedReasonRequired, CashErrorCodes.English(CashErrorCodes.PlannedReasonRequired));
    }

    private void Touch(Guid updatedBy, IClock clock)
    {
        UpdatedAt = clock.UtcNow;
        UpdatedBy = updatedBy;
        RowVersion++;
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
