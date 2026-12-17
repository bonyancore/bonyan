using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Settings;

public sealed class ExchangeRate : ITenantScopedEntity, IAuditableEntity
{
    public static readonly string[] ValidRateTypes = ["spot", "contract", "budget"];
    public static readonly string[] ValidSourceKinds = ["manual", "import", "feed", "bank_quote"];

    private ExchangeRate() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string FromCurrency { get; private set; } = default!;
    public string ToCurrency { get; private set; } = default!;
    public string RateType { get; private set; } = "spot";
    public decimal Rate { get; private set; }
    public DateOnly RateDate { get; private set; }
    public DateOnly? ValidToDate { get; private set; }
    public string SourceKind { get; private set; } = "manual";
    public string? Reference { get; private set; }
    public Guid? ProjectId { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static ExchangeRate Create(
        Guid id,
        TenantId tenantId,
        string fromCurrency,
        string toCurrency,
        string rateType,
        decimal rate,
        DateOnly rateDate,
        DateOnly? validToDate = null,
        string sourceKind = "manual",
        string? reference = null,
        Guid? projectId = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id cannot be empty.", nameof(id));
        }
        tenantId.EnsureValid();

        var from = fromCurrency.Trim().ToUpperInvariant();
        var to = toCurrency.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to) || from == to)
        {
            throw new ArgumentException("FromCurrency and ToCurrency must be non-empty and distinct.");
        }

        var normType = rateType.Trim().ToLowerInvariant();
        if (!ValidRateTypes.Contains(normType, StringComparer.Ordinal))
        {
            throw new ArgumentException($"Invalid rate type '{rateType}'.", nameof(rateType));
        }

        if (rate <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(rate), "Rate must be positive.");
        }

        var normSource = string.IsNullOrWhiteSpace(sourceKind) ? "manual" : sourceKind.Trim().ToLowerInvariant();
        if (!ValidSourceKinds.Contains(normSource, StringComparer.Ordinal))
        {
            throw new ArgumentException($"Invalid source kind '{sourceKind}'.", nameof(sourceKind));
        }

        if (validToDate.HasValue && validToDate.Value < rateDate)
        {
            throw new ArgumentException("ValidToDate cannot precede RateDate.", nameof(validToDate));
        }

        return new ExchangeRate
        {
            Id = id,
            TenantId = tenantId,
            FromCurrency = from,
            ToCurrency = to,
            RateType = normType,
            Rate = rate,
            RateDate = rateDate,
            ValidToDate = validToDate,
            SourceKind = normSource,
            Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(),
            ProjectId = projectId
        };
    }
}
