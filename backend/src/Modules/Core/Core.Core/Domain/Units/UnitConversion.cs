using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Units;

/// <summary>
/// Conversion between two units (Spec 02 §4.1.4: core.unit_conversions).
/// <c>qty_to = qty_from * factor</c>. A null <see cref="MaterialId"/> means the row
/// applies to every material; a material-specific row wins over the general one.
/// </summary>
public sealed class UnitConversion : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private UnitConversion() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string FromUnitCode { get; private set; } = default!;
    public string ToUnitCode { get; private set; } = default!;
    public decimal Factor { get; private set; }
    public Guid? MaterialId { get; private set; }
    public string Kind { get; private set; } = default!;
    public string? Note { get; private set; }

    // IConcurrencyVersioned
    public uint RowVersion { get; set; }

    // IAuditableEntity
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static UnitConversion Create(
        Guid id,
        TenantId tenantId,
        string fromUnitCode,
        string toUnitCode,
        decimal factor,
        string kind,
        Guid? materialId = null,
        string? note = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Id cannot be empty.", nameof(id));

        tenantId.EnsureValid();

        if (string.IsNullOrWhiteSpace(fromUnitCode) || string.IsNullOrWhiteSpace(toUnitCode))
            throw new ArgumentException("Unit codes are required.");

        var normalizedFrom = fromUnitCode.Trim().ToLowerInvariant();
        var normalizedTo = toUnitCode.Trim().ToLowerInvariant();

        if (string.Equals(normalizedFrom, normalizedTo, StringComparison.Ordinal))
            throw new DomainRuleViolation("core.unit_conversion_same_unit");

        if (factor <= 0)
            throw new DomainRuleViolation("core.unit_factor_invalid");

        if (string.IsNullOrWhiteSpace(kind))
            throw new DomainRuleViolation("core.unit_conversion_kind_invalid");

        var normalizedKind = UnitConversionKinds.Normalize(kind);
        if (!UnitConversionKinds.IsValid(normalizedKind))
            throw new DomainRuleViolation("core.unit_conversion_kind_invalid");

        if (materialId == Guid.Empty)
            throw new ArgumentException("MaterialId cannot be empty; use null for a general conversion.", nameof(materialId));

        return new UnitConversion
        {
            Id = id,
            TenantId = tenantId,
            FromUnitCode = normalizedFrom,
            ToUnitCode = normalizedTo,
            Factor = factor,
            Kind = normalizedKind,
            MaterialId = materialId,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()
        };
    }

    public void UpdateFactor(decimal factor, string? note)
    {
        if (factor <= 0)
            throw new DomainRuleViolation("core.unit_factor_invalid");

        Factor = factor;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }
}
