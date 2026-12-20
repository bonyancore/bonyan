using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// Post-dated cheque register for Cash Flow R1 (Phase 6.2 / Spec 10).
/// Tracks issued and received cheques through their settlement lifecycle.
/// </summary>
public sealed class Cheque
{
    public const string DirectionIssued = "issued";
    public const string DirectionReceived = "received";

    public const string StatusPending = "pending";
    public const string StatusDeposited = "deposited";
    public const string StatusCleared = "cleared";
    public const string StatusBounced = "bounced";
    public const string StatusCancelled = "cancelled";

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid? ProjectId { get; private set; }
    public Guid? BankAccountId { get; private set; }
    public string Direction { get; private set; } = DirectionIssued;
    public string ChequeNumber { get; private set; } = string.Empty;
    public string BankName { get; private set; } = string.Empty;
    public string CounterpartyName { get; private set; } = string.Empty;
    public Guid? CounterpartyPartyId { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "EGP";
    public DateOnly IssueDate { get; private set; }
    public DateOnly DueDate { get; private set; }
    public string Status { get; private set; } = StatusPending;
    public DateOnly? StatusDate { get; private set; }
    public string? SourceType { get; private set; }
    public Guid? SourceId { get; private set; }
    public string? Notes { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private Cheque() { }

    public static Cheque Create(
        Guid tenantId,
        Guid? projectId,
        Guid? bankAccountId,
        string direction,
        string chequeNumber,
        string bankName,
        string counterpartyName,
        Guid? counterpartyPartyId,
        decimal amount,
        string currency,
        DateOnly issueDate,
        DateOnly dueDate,
        string? sourceType,
        Guid? sourceId,
        string? notes,
        Guid actorId,
        IClock clock)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId is required.", nameof(tenantId));
        var normalizedDirection = direction?.Trim().ToLowerInvariant();
        if (normalizedDirection is not (DirectionIssued or DirectionReceived))
            throw new ArgumentException("Direction must be 'issued' or 'received'.", nameof(direction));
        if (string.IsNullOrWhiteSpace(chequeNumber)) throw new ArgumentException("Cheque number is required.", nameof(chequeNumber));
        if (string.IsNullOrWhiteSpace(bankName)) throw new ArgumentException("Bank name is required.", nameof(bankName));
        if (string.IsNullOrWhiteSpace(counterpartyName)) throw new ArgumentException("Counterparty name is required.", nameof(counterpartyName));
        if (amount <= 0m) throw new ArgumentException("Cheque amount must be positive.", nameof(amount));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new ArgumentException("A 3-letter currency code is required.", nameof(currency));
        if (dueDate < issueDate) throw new ArgumentException("Due date cannot be before issue date.", nameof(dueDate));

        var now = clock.UtcNow;
        return new Cheque
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ProjectId = projectId,
            BankAccountId = bankAccountId,
            Direction = normalizedDirection,
            ChequeNumber = chequeNumber.Trim(),
            BankName = bankName.Trim(),
            CounterpartyName = counterpartyName.Trim(),
            CounterpartyPartyId = counterpartyPartyId,
            Amount = decimal.Round(amount, 4, MidpointRounding.AwayFromZero),
            Currency = currency.Trim().ToUpperInvariant(),
            IssueDate = issueDate,
            DueDate = dueDate,
            Status = StatusPending,
            SourceType = string.IsNullOrWhiteSpace(sourceType) ? null : sourceType.Trim(),
            SourceId = sourceId,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            CreatedBy = actorId,
            CreatedAt = now,
            UpdatedBy = actorId,
            UpdatedAt = now
        };
    }

    public void MarkDeposited(DateOnly effectiveDate, string? notes, Guid actorId, IClock clock)
    {
        if (Status != StatusPending)
            throw new InvalidOperationException("Only pending cheques can be marked deposited.");
        Transition(StatusDeposited, effectiveDate, notes, actorId, clock);
    }

    public void MarkCleared(DateOnly effectiveDate, string? notes, Guid actorId, IClock clock)
    {
        if (Status is not (StatusPending or StatusDeposited))
            throw new InvalidOperationException("Only pending or deposited cheques can be cleared.");
        Transition(StatusCleared, effectiveDate, notes, actorId, clock);
    }

    public void MarkBounced(DateOnly effectiveDate, string? notes, Guid actorId, IClock clock)
    {
        if (Status is not (StatusPending or StatusDeposited))
            throw new InvalidOperationException("Only pending or deposited cheques can be marked bounced.");
        Transition(StatusBounced, effectiveDate, notes, actorId, clock);
    }

    public void Cancel(DateOnly effectiveDate, string? notes, Guid actorId, IClock clock)
    {
        if (Status != StatusPending)
            throw new InvalidOperationException("Only pending cheques can be cancelled.");
        Transition(StatusCancelled, effectiveDate, notes, actorId, clock);
    }

    private void Transition(string nextStatus, DateOnly effectiveDate, string? notes, Guid actorId, IClock clock)
    {
        Status = nextStatus;
        StatusDate = effectiveDate;
        if (notes is not null) Notes = string.IsNullOrWhiteSpace(notes) ? Notes : notes.Trim();
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }
}
