using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// Cash commitment register for Cash Flow R1 (Phase 6.2 / Spec 10).
/// Commitments represent issued purchase orders or other firm obligations that are NOT yet due payables.
/// </summary>
public sealed class Commitment
{
    public const string StatusOpen = "open";
    public const string StatusPartiallySettled = "partially_settled";
    public const string StatusSettled = "settled";
    public const string StatusCancelled = "cancelled";

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public string SourceType { get; private set; } = "manual";
    public Guid? SourceId { get; private set; }
    public string? ReferenceNumber { get; private set; }
    public string CounterpartyName { get; private set; } = string.Empty;
    public Guid? CounterpartyPartyId { get; private set; }
    public decimal OriginalAmount { get; private set; }
    public decimal RemainingAmount { get; private set; }
    public string Currency { get; private set; } = "EGP";
    public DateOnly ExpectedDate { get; private set; }
    public string Status { get; private set; } = StatusOpen;
    public string? Notes { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private Commitment() { }

    public static Commitment Create(
        Guid tenantId,
        Guid projectId,
        string sourceType,
        Guid? sourceId,
        string? referenceNumber,
        string counterpartyName,
        Guid? counterpartyPartyId,
        decimal amount,
        string currency,
        DateOnly expectedDate,
        string? notes,
        Guid actorId,
        IClock clock)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId is required.", nameof(tenantId));
        if (projectId == Guid.Empty) throw new ArgumentException("ProjectId is required.", nameof(projectId));
        if (string.IsNullOrWhiteSpace(counterpartyName)) throw new ArgumentException("Counterparty name is required.", nameof(counterpartyName));
        if (amount <= 0m) throw new ArgumentException("Commitment amount must be positive.", nameof(amount));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new ArgumentException("A 3-letter currency code is required.", nameof(currency));

        var rounded = decimal.Round(amount, 4, MidpointRounding.AwayFromZero);
        var now = clock.UtcNow;
        return new Commitment
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ProjectId = projectId,
            SourceType = string.IsNullOrWhiteSpace(sourceType) ? "manual" : sourceType.Trim().ToLowerInvariant(),
            SourceId = sourceId,
            ReferenceNumber = string.IsNullOrWhiteSpace(referenceNumber) ? null : referenceNumber.Trim(),
            CounterpartyName = counterpartyName.Trim(),
            CounterpartyPartyId = counterpartyPartyId,
            OriginalAmount = rounded,
            RemainingAmount = rounded,
            Currency = currency.Trim().ToUpperInvariant(),
            ExpectedDate = expectedDate,
            Status = StatusOpen,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            CreatedBy = actorId,
            CreatedAt = now,
            UpdatedBy = actorId,
            UpdatedAt = now
        };
    }

    public void ApplySettlement(decimal amount, string? notes, Guid actorId, IClock clock)
    {
        if (Status is StatusSettled or StatusCancelled)
            throw new InvalidOperationException("Cannot settle a closed commitment.");
        if (amount <= 0m || amount > RemainingAmount)
            throw new ArgumentException("Settlement amount must be positive and cannot exceed remaining commitment.", nameof(amount));

        RemainingAmount = decimal.Round(RemainingAmount - amount, 4, MidpointRounding.AwayFromZero);
        Status = RemainingAmount == 0m ? StatusSettled : StatusPartiallySettled;
        if (!string.IsNullOrWhiteSpace(notes)) Notes = notes.Trim();
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }

    public void Cancel(string? notes, Guid actorId, IClock clock)
    {
        if (Status is StatusSettled or StatusCancelled)
            throw new InvalidOperationException("Commitment is already closed.");
        RemainingAmount = 0m;
        Status = StatusCancelled;
        if (!string.IsNullOrWhiteSpace(notes)) Notes = notes.Trim();
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }
}
