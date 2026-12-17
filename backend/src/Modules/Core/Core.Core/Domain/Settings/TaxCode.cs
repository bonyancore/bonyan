using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Settings;

public sealed class TaxCode : ITenantScopedEntity, IAuditableEntity
{
    public static readonly string[] ValidTaxTypes = ["vat", "withholding", "stamp", "other"];
    public static readonly string[] ValidAppliesTo = ["purchases", "sales", "both"];

    private TaxCode() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string Code { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public string TaxType { get; private set; } = default!;
    public string AppliesTo { get; private set; } = default!;
    public bool IsRecoverable { get; private set; }
    public bool IsDefault { get; private set; }
    public bool IsActive { get; private set; } = true;

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public ICollection<TaxCodeRate> Rates { get; private set; } = new List<TaxCodeRate>();

    public static TaxCode Create(
        Guid id,
        TenantId tenantId,
        string code,
        string nameAr,
        string nameEn,
        string taxType,
        string appliesTo,
        bool isRecoverable = true,
        bool isDefault = false)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id cannot be empty.", nameof(id));
        }
        tenantId.EnsureValid();
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new ArgumentException("Code is required.", nameof(code));
        }
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
        {
            throw new ArgumentException("Arabic and English names are required.", nameof(nameAr));
        }

        var normType = taxType.Trim().ToLowerInvariant();
        if (!ValidTaxTypes.Contains(normType, StringComparer.Ordinal))
        {
            throw new ArgumentException($"Invalid tax type '{taxType}'.", nameof(taxType));
        }

        var normApplies = appliesTo.Trim().ToLowerInvariant();
        if (!ValidAppliesTo.Contains(normApplies, StringComparer.Ordinal))
        {
            throw new ArgumentException($"Invalid appliesTo '{appliesTo}'.", nameof(appliesTo));
        }

        return new TaxCode
        {
            Id = id,
            TenantId = tenantId,
            Code = code.Trim().ToUpperInvariant(),
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            TaxType = normType,
            AppliesTo = normApplies,
            IsRecoverable = isRecoverable,
            IsDefault = isDefault,
            IsActive = true
        };
    }

    public void Update(string? nameAr, string? nameEn, bool? isRecoverable, bool? isDefault, bool? isActive)
    {
        if (!string.IsNullOrWhiteSpace(nameAr))
        {
            NameAr = nameAr.Trim();
        }
        if (!string.IsNullOrWhiteSpace(nameEn))
        {
            NameEn = nameEn.Trim();
        }
        if (isRecoverable.HasValue)
        {
            IsRecoverable = isRecoverable.Value;
        }
        if (isDefault.HasValue)
        {
            IsDefault = isDefault.Value;
        }
        if (isActive.HasValue)
        {
            IsActive = isActive.Value;
        }
    }

    public void SetDefault(bool isDefault) => IsDefault = isDefault;

    /// <summary>
    /// BR-COR-04: appends a new rate starting at <paramref name="effectiveFrom"/>.
    /// Closes any currently open rate (<c>EffectiveTo == null</c>) whose <c>EffectiveFrom &lt; effectiveFrom</c>
    /// to <c>effectiveFrom.AddDays(-1)</c>. Returns false if the new range overlaps an existing closed/later rate.
    /// </summary>
    public bool TryAddRate(Guid rateId, decimal ratePercent, DateOnly effectiveFrom, out TaxCodeRate? added)
    {
        if (ratePercent < 0m || ratePercent > 100m)
        {
            throw new ArgumentOutOfRangeException(nameof(ratePercent), "Rate percent must be between 0 and 100.");
        }

        foreach (var existing in Rates)
        {
            if (existing.EffectiveTo is null)
            {
                if (existing.EffectiveFrom >= effectiveFrom)
                {
                    added = null;
                    return false;
                }
            }
            else if (effectiveFrom <= existing.EffectiveTo.Value)
            {
                added = null;
                return false;
            }
        }

        foreach (var open in Rates.Where(r => r.EffectiveTo is null))
        {
            open.CloseAt(effectiveFrom.AddDays(-1));
        }

        added = TaxCodeRate.Create(rateId, TenantId, Id, ratePercent, effectiveFrom, null);
        Rates.Add(added);
        return true;
    }

    public TaxCodeRate? ResolveRate(DateOnly onDate) =>
        Rates.FirstOrDefault(r =>
            r.EffectiveFrom <= onDate &&
            (r.EffectiveTo is null || r.EffectiveTo.Value >= onDate));

    public static decimal ComputeTax(decimal baseAmount, decimal ratePercent, int currencyDecimals = 2) =>
        Math.Round(baseAmount * ratePercent / 100m, currencyDecimals, MidpointRounding.AwayFromZero);
}

public sealed class TaxCodeRate : ITenantScopedEntity, IAuditableEntity
{
    private TaxCodeRate() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid TaxCodeId { get; private set; }
    public decimal RatePercent { get; private set; }
    public DateOnly EffectiveFrom { get; private set; }
    public DateOnly? EffectiveTo { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static TaxCodeRate Create(
        Guid id,
        TenantId tenantId,
        Guid taxCodeId,
        decimal ratePercent,
        DateOnly effectiveFrom,
        DateOnly? effectiveTo)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id cannot be empty.", nameof(id));
        }
        tenantId.EnsureValid();
        if (ratePercent < 0m || ratePercent > 100m)
        {
            throw new ArgumentOutOfRangeException(nameof(ratePercent));
        }
        if (effectiveTo.HasValue && effectiveTo.Value < effectiveFrom)
        {
            throw new ArgumentException("EffectiveTo cannot precede EffectiveFrom.", nameof(effectiveTo));
        }

        return new TaxCodeRate
        {
            Id = id,
            TenantId = tenantId,
            TaxCodeId = taxCodeId,
            RatePercent = ratePercent,
            EffectiveFrom = effectiveFrom,
            EffectiveTo = effectiveTo
        };
    }

    public void CloseAt(DateOnly effectiveTo)
    {
        if (effectiveTo < EffectiveFrom)
        {
            throw new ArgumentException("EffectiveTo cannot precede EffectiveFrom.", nameof(effectiveTo));
        }
        EffectiveTo = effectiveTo;
    }
}
