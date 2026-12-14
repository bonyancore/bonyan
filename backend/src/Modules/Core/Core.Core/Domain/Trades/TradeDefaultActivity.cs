using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Trades;

/// <summary>
/// One activity Planning seeds into a trade's schedule (Spec 02 §4.3.2: core.trade_default_activities).
/// </summary>
public sealed class TradeDefaultActivity : ITenantScopedEntity, IAuditableEntity
{
    private TradeDefaultActivity() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid TradeId { get; private set; }
    public int SortOrder { get; private set; }
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public string? DefaultUnitCode { get; private set; }
    public int? TypicalDurationDays { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static TradeDefaultActivity Create(
        Guid id,
        TenantId tenantId,
        Guid tradeId,
        int sortOrder,
        string nameAr,
        string nameEn,
        string? defaultUnitCode = null,
        int? typicalDurationDays = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("ActivityId cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        if (tradeId == Guid.Empty)
            throw new ArgumentException("TradeId cannot be empty.", nameof(tradeId));
        if (sortOrder <= 0)
            throw new ArgumentException("Sort order must be positive.", nameof(sortOrder));
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.trade_activity_name_required");
        if (typicalDurationDays is < 0)
            throw new ArgumentException("Typical duration cannot be negative.", nameof(typicalDurationDays));

        return new TradeDefaultActivity
        {
            Id = id,
            TenantId = tenantId,
            TradeId = tradeId,
            SortOrder = sortOrder,
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            DefaultUnitCode = string.IsNullOrWhiteSpace(defaultUnitCode)
                ? null
                : defaultUnitCode.Trim().ToLowerInvariant(),
            TypicalDurationDays = typicalDurationDays
        };
    }

    /// <summary>BR-COR-30: a re-run of the seed refreshes rows the tenant has not customised.</summary>
    public bool ApplySeed(string nameAr, string nameEn, string? defaultUnitCode, int? typicalDurationDays)
    {
        if (NameAr == nameAr && NameEn == nameEn
            && DefaultUnitCode == defaultUnitCode && TypicalDurationDays == typicalDurationDays)
        {
            return false;
        }

        (NameAr, NameEn, DefaultUnitCode, TypicalDurationDays) = (nameAr, nameEn, defaultUnitCode, typicalDurationDays);
        return true;
    }
}
