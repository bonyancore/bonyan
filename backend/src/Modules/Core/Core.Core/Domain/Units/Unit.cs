using Construction.Core.Core.Domain;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Units;

/// <summary>
/// Unit of measure aggregate (Spec 02 §4.1.3: core.units).
/// The 40 system units are seeded by GLD-201 and cannot be renamed or deactivated.
/// </summary>
public sealed class Unit : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private Unit() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string Code { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public string? SymbolAr { get; private set; }
    public string? SymbolEn { get; private set; }
    public string Dimension { get; private set; } = default!;

    /// <summary>Base unit of the same dimension; null when this unit is itself a base unit.</summary>
    public string? BaseUnitCode { get; private set; }

    /// <summary>
    /// Multiplier to the base unit. Null for pack units (e.g. bag), whose conversion
    /// is material-specific and lives in <see cref="UnitConversion"/>.
    /// </summary>
    public decimal? ToBaseFactor { get; private set; }

    public int QuantityDecimals { get; private set; }
    public bool IsSystem { get; private set; }
    public bool IsActive { get; private set; }
    public int SortOrder { get; private set; }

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

    public static Unit Create(
        Guid id,
        TenantId tenantId,
        string code,
        string nameAr,
        string nameEn,
        string dimension,
        int sortOrder,
        int quantityDecimals = 2,
        string? baseUnitCode = null,
        decimal? toBaseFactor = null,
        string? symbolAr = null,
        string? symbolEn = null,
        bool isSystem = false)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("UnitId cannot be empty.", nameof(id));

        tenantId.EnsureValid();

        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Unit code is required.", nameof(code));

        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.unit_name_required");

        if (string.IsNullOrWhiteSpace(dimension))
            throw new DomainRuleViolation("core.unit_dimension_invalid");

        var normalizedDimension = UnitDimensions.Normalize(dimension);
        if (!UnitDimensions.IsValid(normalizedDimension))
            throw new DomainRuleViolation("core.unit_dimension_invalid");

        if (toBaseFactor.HasValue && toBaseFactor.Value <= 0)
            throw new DomainRuleViolation("core.unit_factor_invalid");

        if (quantityDecimals < 0)
            throw new DomainRuleViolation("core.unit_quantity_decimals_invalid");

        var normalizedBaseUnitCode = string.IsNullOrWhiteSpace(baseUnitCode)
            ? null
            : baseUnitCode.Trim().ToLowerInvariant();

        if (normalizedBaseUnitCode is not null && toBaseFactor is null)
            throw new DomainRuleViolation("core.unit_factor_invalid");

        return new Unit
        {
            Id = id,
            TenantId = tenantId,
            Code = code.Trim().ToLowerInvariant(),
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            SymbolAr = string.IsNullOrWhiteSpace(symbolAr) ? null : symbolAr.Trim(),
            SymbolEn = string.IsNullOrWhiteSpace(symbolEn) ? null : symbolEn.Trim(),
            Dimension = normalizedDimension,
            BaseUnitCode = normalizedBaseUnitCode,
            ToBaseFactor = toBaseFactor,
            QuantityDecimals = quantityDecimals,
            IsSystem = isSystem,
            IsActive = true,
            SortOrder = sortOrder
        };
    }

    public void Retire()
    {
        if (IsSystem)
            throw new DomainRuleViolation("core.unit_system_immutable");

        IsActive = false;
    }

    public void Restore()
    {
        if (IsSystem)
            throw new DomainRuleViolation("core.unit_system_immutable");

        IsActive = true;
    }

    public void UpdateDetails(string nameAr, string nameEn, string? symbolAr, string? symbolEn, int sortOrder)
    {
        if (IsSystem)
            throw new DomainRuleViolation("core.unit_system_immutable");

        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.unit_name_required");

        NameAr = nameAr.Trim();
        NameEn = nameEn.Trim();
        SymbolAr = string.IsNullOrWhiteSpace(symbolAr) ? null : symbolAr.Trim();
        SymbolEn = string.IsNullOrWhiteSpace(symbolEn) ? null : symbolEn.Trim();
        SortOrder = sortOrder;
    }
}
