using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// Payroll plan category totals for Cash Flow R1 (Phase 6.2 / Spec 10).
/// Stores category-level outflow schedules (never individual employee salaries) and requires
/// dedicated sensitive payroll permissions.
/// </summary>
public sealed class PayrollPlan
{
    public const string StatusPlanned = "planned";
    public const string StatusApproved = "approved";
    public const string StatusPaid = "paid";
    public const string StatusCancelled = "cancelled";

    private static readonly HashSet<string> ValidCategories = new(StringComparer.Ordinal)
    {
        "direct_labor",
        "site_staff",
        "head_office",
        "subcontract_labor",
        "other"
    };

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid? ProjectId { get; private set; }
    public string Category { get; private set; } = "direct_labor";
    public string Label { get; private set; } = string.Empty;
    public DateOnly PayDate { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "EGP";
    public int? Headcount { get; private set; }
    public string Status { get; private set; } = StatusPlanned;
    public string? Notes { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private PayrollPlan() { }

    public static PayrollPlan Create(
        Guid tenantId,
        Guid? projectId,
        string category,
        string label,
        DateOnly payDate,
        decimal amount,
        string currency,
        int? headcount,
        string? notes,
        Guid actorId,
        IClock clock)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId is required.", nameof(tenantId));
        var normalizedCategory = category?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!ValidCategories.Contains(normalizedCategory))
            throw new ArgumentException("Unsupported payroll category.", nameof(category));
        if (string.IsNullOrWhiteSpace(label)) throw new ArgumentException("Label is required.", nameof(label));
        if (amount <= 0m) throw new ArgumentException("Payroll amount must be positive.", nameof(amount));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new ArgumentException("A 3-letter currency code is required.", nameof(currency));
        if (headcount is < 0) throw new ArgumentException("Headcount cannot be negative.", nameof(headcount));

        var now = clock.UtcNow;
        return new PayrollPlan
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ProjectId = projectId,
            Category = normalizedCategory,
            Label = label.Trim(),
            PayDate = payDate,
            Amount = decimal.Round(amount, 4, MidpointRounding.AwayFromZero),
            Currency = currency.Trim().ToUpperInvariant(),
            Headcount = headcount,
            Status = StatusPlanned,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            CreatedBy = actorId,
            CreatedAt = now,
            UpdatedBy = actorId,
            UpdatedAt = now
        };
    }

    public void UpdatePlanned(string? label, DateOnly? payDate, decimal? amount, int? headcount, string? notes, Guid actorId, IClock clock)
    {
        if (Status != StatusPlanned)
            throw new InvalidOperationException("Only planned payroll entries can be edited.");
        if (label is not null)
        {
            if (string.IsNullOrWhiteSpace(label)) throw new ArgumentException("Label cannot be empty.", nameof(label));
            Label = label.Trim();
        }
        if (payDate.HasValue) PayDate = payDate.Value;
        if (amount.HasValue)
        {
            if (amount.Value <= 0m) throw new ArgumentException("Payroll amount must be positive.", nameof(amount));
            Amount = decimal.Round(amount.Value, 4, MidpointRounding.AwayFromZero);
        }
        if (headcount.HasValue)
        {
            if (headcount.Value < 0) throw new ArgumentException("Headcount cannot be negative.", nameof(headcount));
            Headcount = headcount.Value;
        }
        if (notes is not null) Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }

    public void Approve(Guid actorId, IClock clock)
    {
        if (Status != StatusPlanned)
            throw new InvalidOperationException("Only planned payroll entries can be approved.");
        Status = StatusApproved;
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }

    public void MarkPaid(Guid actorId, IClock clock)
    {
        if (Status != StatusApproved)
            throw new InvalidOperationException("Only approved payroll entries can be marked paid.");
        Status = StatusPaid;
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }

    public void Cancel(Guid actorId, IClock clock)
    {
        if (Status is StatusPaid or StatusCancelled)
            throw new InvalidOperationException("Paid or already cancelled payroll entries cannot be cancelled.");
        Status = StatusCancelled;
        UpdatedBy = actorId;
        UpdatedAt = clock.UtcNow;
    }
}
