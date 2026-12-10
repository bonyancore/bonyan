using Construction.Core.Core.Domain;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.CostCodes;

/// <summary>
/// Cost code tree node (Spec 02 §4.3.3: core.cost_codes).
/// Up to 6 levels; only leaves are postable, and a code that has ever been used is
/// deactivated rather than deleted. The <see cref="Path"/> and <see cref="Level"/> are
/// derived from the parent by the application layer, which also owns the cycle check.
/// </summary>
public sealed class CostCode : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private CostCode() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string Code { get; private set; } = default!;
    public Guid? ParentId { get; private set; }
    public int Level { get; private set; }
    public string Path { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public Guid? TradeId { get; private set; }
    public string? Category { get; private set; }
    public bool IsPostable { get; private set; }
    public string? DefaultUnitCode { get; private set; }
    public bool IsActive { get; private set; }
    public int SortOrder { get; private set; }
    public string? SeedKey { get; private set; }
    public bool IsCustomized { get; private set; }

    /// <summary>00 §3.2: how the row was created ("ui" unless an import wrote it).</summary>
    public string Source { get; private set; } = RecordSources.Ui;

    /// <summary>The platform import batch that created the row; null until Platform passes it to handlers.</summary>
    public Guid? ImportBatchId { get; private set; }

    public void MarkImported(Guid? importBatchId = null)
    {
        Source = RecordSources.Import;
        ImportBatchId = importBatchId;
    }

    // IConcurrencyVersioned
    public uint RowVersion { get; set; }

    // IAuditableEntity
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static CostCode Create(
        Guid id,
        TenantId tenantId,
        string code,
        string nameAr,
        string nameEn,
        int level,
        string path,
        int sortOrder,
        bool isPostable,
        Guid? parentId = null,
        string? category = null,
        Guid? tradeId = null,
        string? defaultUnitCode = null,
        string? seedKey = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("CostCodeId cannot be empty.", nameof(id));

        tenantId.EnsureValid();

        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Code is required.", nameof(code));

        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.cost_code_name_required");

        if (level is < CostCodeHierarchy.MinLevel or > CostCodeHierarchy.MaxLevel)
            throw new DomainRuleViolation("core.cost_code_level_invalid");

        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Path is required.", nameof(path));

        if (parentId == id)
            throw new DomainRuleViolation("core.cost_code_cycle");

        var normalizedCategory = NormalizeCategory(category);

        if (isPostable && normalizedCategory is null)
            throw new DomainRuleViolation("core.cost_code_category_required");

        return new CostCode
        {
            Id = id,
            TenantId = tenantId,
            Code = code.Trim(),
            ParentId = parentId,
            Level = level,
            Path = path.Trim(),
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            TradeId = tradeId == Guid.Empty ? null : tradeId,
            Category = normalizedCategory,
            IsPostable = isPostable,
            DefaultUnitCode = string.IsNullOrWhiteSpace(defaultUnitCode)
                ? null
                : defaultUnitCode.Trim().ToLowerInvariant(),
            IsActive = true,
            SortOrder = sortOrder,
            SeedKey = string.IsNullOrWhiteSpace(seedKey) ? null : seedKey.Trim(),
            IsCustomized = string.IsNullOrWhiteSpace(seedKey)
        };
    }

    public void Rename(string nameAr, string nameEn)
    {
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.cost_code_name_required");

        NameAr = nameAr.Trim();
        NameEn = nameEn.Trim();
        IsCustomized = true;
    }

    /// <summary>Updates the editable details. A postable code must keep a valid category.</summary>
    public void UpdateDetails(
        string nameAr,
        string nameEn,
        int sortOrder,
        string? category = null,
        string? defaultUnitCode = null)
    {
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.cost_code_name_required");

        var normalizedCategory = NormalizeCategory(category);

        if (IsPostable && normalizedCategory is null)
            throw new DomainRuleViolation("core.cost_code_category_required");

        NameAr = nameAr.Trim();
        NameEn = nameEn.Trim();
        SortOrder = sortOrder;
        Category = normalizedCategory;
        DefaultUnitCode = string.IsNullOrWhiteSpace(defaultUnitCode)
            ? null
            : defaultUnitCode.Trim().ToLowerInvariant();
        IsCustomized = true;
    }

    /// <summary>BR-COR-30: a re-run of the seed refreshes rows the tenant has not customised.</summary>
    public bool ApplySeed(string nameAr, string nameEn, int sortOrder)
    {
        if (IsCustomized || (NameAr == nameAr && NameEn == nameEn && SortOrder == sortOrder))
        {
            return false;
        }

        (NameAr, NameEn, SortOrder) = (nameAr, nameEn, sortOrder);
        return true;
    }

    public void Retire() => IsActive = false;

    public void Restore() => IsActive = true;

    /// <summary>Re-points the node after a move; the application layer recomputes path and level. Code = path.</summary>
    public void Reparent(Guid? parentId, string path, int level)
    {
        if (parentId == Id)
            throw new DomainRuleViolation("core.cost_code_cycle");

        if (level is < CostCodeHierarchy.MinLevel or > CostCodeHierarchy.MaxLevel)
            throw new DomainRuleViolation("core.cost_code_level_invalid");

        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Path is required.", nameof(path));

        ParentId = parentId;
        Path = path.Trim();
        Code = Path;
        Level = level;
    }

    private static string? NormalizeCategory(string? category)
    {
        if (string.IsNullOrWhiteSpace(category))
            return null;

        var normalized = CostCodeCategories.Normalize(category);

        if (!CostCodeCategories.IsValid(normalized))
            throw new DomainRuleViolation("core.cost_code_category_invalid");

        return normalized;
    }
}
