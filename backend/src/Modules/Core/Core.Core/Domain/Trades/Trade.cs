using Construction.Core.Core.Domain.WorkPackages;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Trades;

/// <summary>A trade of the tenant's library (Spec 02 §4.3.2: core.trades).</summary>
public sealed class Trade : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private Trade() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string Code { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public string PrimaryUnitCode { get; private set; } = default!;
    public string? SecondaryUnitCode { get; private set; }

    /// <summary>The cost code a new work package of this trade suggests first (Spec 02 §7.3).</summary>
    public Guid? DefaultCostCodeId { get; private set; }
    public string? TypicalMeasureText { get; private set; }
    public ProgressMethod DefaultProgressMethod { get; private set; }
    public bool IsTimeRelated { get; private set; }
    public bool IsOptional { get; private set; }
    public bool IsEnabled { get; private set; }
    public string? SeedKey { get; private set; }
    public bool IsCustomized { get; private set; }
    public int SortOrder { get; private set; }

    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static Trade Create(
        Guid id,
        TenantId tenantId,
        string code,
        string nameAr,
        string nameEn,
        string primaryUnitCode,
        ProgressMethod defaultProgressMethod,
        int sortOrder,
        string? secondaryUnitCode = null,
        bool isOptional = false,
        string? seedKey = null,
        bool isTimeRelated = false,
        string? typicalMeasureText = null,
        Guid? defaultCostCodeId = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("TradeId cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Trade code is required.", nameof(code));
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.trade_name_required");
        if (string.IsNullOrWhiteSpace(primaryUnitCode))
            throw new DomainRuleViolation("core.trade_unit_required");

        return new Trade
        {
            Id = id,
            TenantId = tenantId,
            Code = code.Trim(),
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            PrimaryUnitCode = primaryUnitCode.Trim().ToLowerInvariant(),
            SecondaryUnitCode = string.IsNullOrWhiteSpace(secondaryUnitCode)
                ? null
                : secondaryUnitCode.Trim().ToLowerInvariant(),
            TypicalMeasureText = typicalMeasureText,
            DefaultCostCodeId = defaultCostCodeId,
            IsTimeRelated = isTimeRelated,
            DefaultProgressMethod = defaultProgressMethod,
            SortOrder = sortOrder,
            IsOptional = isOptional,
            // Optional trades are switched off until the tenant asks for them (Spec 02 §4.3.6).
            IsEnabled = !isOptional,
            SeedKey = seedKey
        };
    }

    /// <summary>Edits the tenant-owned fields. The code stays fixed so cost codes and templates keep their link.</summary>
    public void UpdateDetails(
        string nameAr,
        string nameEn,
        string primaryUnitCode,
        ProgressMethod defaultProgressMethod,
        int sortOrder,
        string? secondaryUnitCode = null,
        string? typicalMeasureText = null,
        bool isTimeRelated = false,
        bool isOptional = false)
    {
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.trade_name_required");
        if (string.IsNullOrWhiteSpace(primaryUnitCode))
            throw new DomainRuleViolation("core.trade_unit_required");

        NameAr = nameAr.Trim();
        NameEn = nameEn.Trim();
        PrimaryUnitCode = primaryUnitCode.Trim().ToLowerInvariant();
        SecondaryUnitCode = string.IsNullOrWhiteSpace(secondaryUnitCode)
            ? null
            : secondaryUnitCode.Trim().ToLowerInvariant();
        TypicalMeasureText = typicalMeasureText;
        DefaultProgressMethod = defaultProgressMethod;
        IsTimeRelated = isTimeRelated;
        IsOptional = isOptional;
        SortOrder = sortOrder;
        // A tenant edit wins over a later seed refresh (BR-COR-30).
        IsCustomized = true;
    }

    public void SetDefaultCostCode(Guid? costCodeId) => DefaultCostCodeId = costCodeId;

    public void Disable() => IsEnabled = false;

    public void Enable() => IsEnabled = true;

    /// <summary>BR-COR-30: a re-run of the seed refreshes rows the tenant has not customised.</summary>
    public bool ApplySeed(string nameAr, string nameEn, ProgressMethod method, bool isTimeRelated, int sortOrder)
    {
        if (IsCustomized
            || (NameAr == nameAr && NameEn == nameEn && DefaultProgressMethod == method
                && IsTimeRelated == isTimeRelated && SortOrder == sortOrder))
        {
            return false;
        }

        (NameAr, NameEn, DefaultProgressMethod, IsTimeRelated, SortOrder) =
            (nameAr, nameEn, method, isTimeRelated, sortOrder);
        return true;
    }
}
