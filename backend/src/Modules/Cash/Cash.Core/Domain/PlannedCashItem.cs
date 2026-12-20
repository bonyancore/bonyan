using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// Manual planned cash inflow/outflow items (overheads, loans, taxes, etc.) for Cash Flow R1 (Phase 6.2).
/// Confidence labels distinguish committed items from expected/assumed planning items.
/// </summary>
public sealed class PlannedCashItem
{
    public const string StatusPlanned = "planned";
    public const string StatusRealized = "realized";
    public const string StatusCancelled = "cancelled";

    private static readonly HashSet<string> ValidDirections = new(StringComparer.Ordinal) { "inflow", "outflow" };
    private static readonly HashSet<string> ValidCategories = new(StringComparer.Ordinal) { "overhead", "loan", "tax", "deposit", "equity", "other" };
    private static readonly HashSet<string> ValidConfidence = new(StringComparer.Ordinal) { "committed", "expected", "assumed" };

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid? ProjectId { get; private set; }
    public string Direction { get; private set; } = "outflow";
    public string Category { get; private set; } = "overhead";
    public string Label { get; private set; } = string.Empty;
    public DateOnly ExpectedDate { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "EGP";
    public string Confidence { get; private set; } = "expected";
    public string Status { get; private set; } = StatusPlanned;
    public string? Notes { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private PlannedCashItem() { }

    public static PlannedCashItem Create(
        Guid tenantId,
        Guid? projectId,
        string direction,
        string category,
        string label,
        DateOnly expectedDate,
        decimal amount,
        string currency,
        string confidence,
        string? notes,
        Guid actorId,
        IClock clock)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId is required.", nameof(tenantId));
        var dir = direction?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!ValidDirections.Contains(dir)) throw new ArgumentException("Direction must be 'inflow' or 'outflow'.", nameof(direction));
        var cat = category?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!ValidCategories.Contains(cat)) throw new ArgumentException("Unsupported planned item category.", nameof(category));
        var conf = confidence?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!ValidConfidence.Contains(conf)) throw new ArgumentException("Confidence must be 'committed', 'expected', or 'assumed'.", nameof(confidence));
        if (string.IsNullOrWhiteSpace(label)) throw new ArgumentException("Label is required.", nameof(label));
        if (amount <= 0m) throw new ArgumentException("Amount must be positive.", nameof(amount));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new ArgumentException("A 3-letter currency code is required.", nameof(currency));

        var now = clock.UtcNow;
        return new PlannedCashItem
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ProjectId = projectId,
            Direction = dir,
            Category = cat,
            Label = label.Trim(),
            ExpectedDate = expectedDate,
            Amount = decimal.Round(amount, 4, MidpointRounding.AwayFromZero),
            Currency = currency.Trim().ToUpperInvariant(),
            Confidence = conf,
            Status = StatusPlanned,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            CreatedBy = actorId,
            CreatedAt = now,
            UpdatedBy = actorId,
            UpdatedAt = now
        };
    }

    public void UpdatePlanned(string? label, DateOnly? expectedDate, decimal? amount, string? confidence, string? notes, Guid actorId, IClock clock)
    {
        if (Status != StatusPlanned) throw new InvalidOperationException("Only planned items can be edited.");
        if (label is not null)
        {
            if (string.IsNullOrWhiteSpace(label)) throw new ArgumentException("Label cannot be empty.", nameof(label));
            Label = label.Trim();
        }
        if (expectedDate.HasValue) ExpectedDate = expectedDate.Value;
        if (amount.HasValue)
        {
            if (amount.Value <= 0m) throw new ArgumentException("Amount must be positive.", nameof(amount));
            Amount = decimal.Round(amount.Value, 4, MidpointRounding.AwayFromZero);
        }
        if (confidence is not null)
        {
            var conf = confidence.Trim().ToLowerInvariant();
            if (!ValidConfidence.Contains(conf)) throw new ArgumentException("Invalid confidence value.", nameof(confidence));
            Confidence = conf;
        }
        if (notes is not null) Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }

    public void MarkRealized(Guid actorId, IClock clock)
    {
        if (Status != StatusPlanned) throw new InvalidOperationException("Only planned items can be marked realized.");
        Status = StatusRealized;
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }

    public void Cancel(Guid actorId, IClock clock)
    {
        if (Status != StatusPlanned) throw new InvalidOperationException("Only planned items can be cancelled.");
        Status = StatusCancelled;
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }
}
