using Construction.Cash.Contracts;
using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// CSH-207: a receivable write-off request. A request starts pending and can only be executed
/// after the shared approval workflow approves it; the owning receivable is never changed
/// directly by the creation endpoint.
/// </summary>
public sealed class ReceivableWriteOff
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid ReceivableId { get; private set; }
    public decimal AmountBase { get; private set; }
    public string Currency { get; private set; } = default!;
    public string Reason { get; private set; } = default!;
    public string Status { get; private set; } = ReceivableWriteOffStatuses.Pending;
    public Guid? ApprovalInstanceId { get; private set; }
    public Guid RequestedBy { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public Guid? DecidedBy { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public string? DecisionComment { get; private set; }
    public Guid? ExecutedBy { get; private set; }
    public DateTimeOffset? ExecutedAt { get; private set; }
    public long RowVersion { get; private set; }

    private ReceivableWriteOff() { }

    public static ReceivableWriteOff Create(
        Guid tenantId,
        Guid projectId,
        Guid receivableId,
        decimal amountBase,
        string currency,
        string reason,
        Guid actorId,
        DateTimeOffset now)
    {
        if (receivableId == Guid.Empty)
            throw new DomainRuleViolation(CashErrorCodes.ReceivableNotFound, CashErrorCodes.English(CashErrorCodes.ReceivableNotFound));
        if (amountBase <= 0m)
            throw new DomainRuleViolation(
                CashErrorCodes.ReceivableWriteOffInvalidAmount,
                CashErrorCodes.English(CashErrorCodes.ReceivableWriteOffInvalidAmount));
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation(
                CashErrorCodes.ReceivableWriteOffReasonRequired,
                CashErrorCodes.English(CashErrorCodes.ReceivableWriteOffReasonRequired));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new DomainRuleViolation(CashErrorCodes.InvalidCurrency, "A 3-letter currency code is required.");

        return new ReceivableWriteOff
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ProjectId = projectId,
            ReceivableId = receivableId,
            AmountBase = decimal.Round(amountBase, 4, MidpointRounding.AwayFromZero),
            Currency = currency.Trim().ToUpperInvariant(),
            Reason = reason.Trim(),
            Status = ReceivableWriteOffStatuses.Pending,
            RequestedBy = actorId,
            RequestedAt = now,
            RowVersion = 0
        };
    }

    public void SetApprovalInstance(Guid instanceId)
    {
        if (instanceId == Guid.Empty)
            throw new ArgumentException("Approval instance id is required.", nameof(instanceId));
        ApprovalInstanceId = instanceId;
        RowVersion++;
    }

    /// <summary>Applies an approval outcome. Returns false when the request was already decided.</summary>
    public bool ApplyApprovalOutcome(bool approved, Guid actorId, string? comment, DateTimeOffset now)
    {
        if (Status != ReceivableWriteOffStatuses.Pending)
        {
            return false;
        }

        Status = approved
            ? ReceivableWriteOffStatuses.Approved
            : ReceivableWriteOffStatuses.Rejected;
        DecidedBy = actorId;
        DecidedAt = now;
        DecisionComment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        RowVersion++;
        return true;
    }

    /// <summary>Marks an approved request as executed. Fails closed before approval.</summary>
    public void MarkExecuted(Guid actorId, DateTimeOffset now)
    {
        if (Status == ReceivableWriteOffStatuses.Executed)
            throw new DomainRuleViolation(
                CashErrorCodes.ReceivableWriteOffAlreadyExecuted,
                CashErrorCodes.English(CashErrorCodes.ReceivableWriteOffAlreadyExecuted));
        if (Status != ReceivableWriteOffStatuses.Approved)
            throw new DomainRuleViolation(
                CashErrorCodes.ReceivableWriteOffNotApproved,
                CashErrorCodes.English(CashErrorCodes.ReceivableWriteOffNotApproved));

        Status = ReceivableWriteOffStatuses.Executed;
        ExecutedBy = actorId;
        ExecutedAt = now;
        RowVersion++;
    }
}
