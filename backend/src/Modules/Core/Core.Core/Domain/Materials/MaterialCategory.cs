using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Materials;

/// <summary>Material category (Spec 02 §4.5: core.material_categories). Drives validity_days and the specs schema.</summary>
public sealed class MaterialCategory : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private MaterialCategory() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string Code { get; private set; } = default!;
    public Guid? ParentId { get; private set; }
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public Guid? TradeId { get; private set; }
    public Guid? DefaultCostCodeId { get; private set; }
    public string? DefaultUnitCode { get; private set; }
    public int ValidityDays { get; private set; }
    public VolatilityClass VolatilityClass { get; private set; }
    public int SortOrder { get; private set; }
    public string? SeedKey { get; private set; }
    public bool IsCustomized { get; private set; }
    public bool IsActive { get; private set; }

    // IConcurrencyVersioned
    public uint RowVersion { get; set; }

    // IAuditableEntity
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static MaterialCategory Create(
        Guid id,
        TenantId tenantId,
        string code,
        string nameAr,
        string nameEn,
        int validityDays,
        VolatilityClass volatilityClass,
        int sortOrder,
        Guid? parentId = null,
        Guid? tradeId = null,
        Guid? defaultCostCodeId = null,
        string? defaultUnitCode = null,
        string? seedKey = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Id cannot be empty.", nameof(id));

        tenantId.EnsureValid();

        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Code is required.", nameof(code));

        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.material_name_required");

        if (validityDays < 1)
            throw new DomainRuleViolation("core.material_validity_invalid");

        if (parentId == id)
            throw new DomainRuleViolation("core.material_category_cycle");

        return new MaterialCategory
        {
            Id = id,
            TenantId = tenantId,
            Code = code.Trim().ToUpperInvariant(),
            ParentId = parentId,
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            TradeId = tradeId == Guid.Empty ? null : tradeId,
            DefaultCostCodeId = defaultCostCodeId == Guid.Empty ? null : defaultCostCodeId,
            DefaultUnitCode = string.IsNullOrWhiteSpace(defaultUnitCode) ? null : defaultUnitCode.Trim().ToLowerInvariant(),
            ValidityDays = validityDays,
            VolatilityClass = volatilityClass,
            SortOrder = sortOrder,
            SeedKey = string.IsNullOrWhiteSpace(seedKey) ? null : seedKey.Trim(),
            IsCustomized = string.IsNullOrWhiteSpace(seedKey),
            IsActive = true
        };
    }

    public void UpdateDetails(
        string nameAr,
        string nameEn,
        int validityDays,
        int sortOrder,
        Guid? defaultCostCodeId,
        string? defaultUnitCode)
    {
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.material_name_required");

        if (validityDays < 1)
            throw new DomainRuleViolation("core.material_validity_invalid");

        NameAr = nameAr.Trim();
        NameEn = nameEn.Trim();
        ValidityDays = validityDays;
        SortOrder = sortOrder;
        DefaultCostCodeId = defaultCostCodeId == Guid.Empty ? null : defaultCostCodeId;
        DefaultUnitCode = string.IsNullOrWhiteSpace(defaultUnitCode) ? null : defaultUnitCode.Trim().ToLowerInvariant();
        IsCustomized = true;
    }

    public void Deactivate() => IsActive = false;

    public void Reactivate() => IsActive = true;
}
