using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Materials;

/// <summary>Alternative name used to find a material (Spec 02 §4.5: core.material_aliases).</summary>
public sealed class MaterialAlias : ITenantScopedEntity, IAuditableEntity
{
    private MaterialAlias() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid MaterialId { get; private set; }
    public string AliasText { get; private set; } = default!;
    public string NormalizedAlias { get; private set; } = default!;

    /// <summary>Null means the alias is global for the tenant.</summary>
    public Guid? SupplierPartyId { get; private set; }

    /// <summary>ar, en or mixed.</summary>
    public string Language { get; private set; } = "mixed";

    /// <summary>synonym, abbreviation, brand_term, misspelling or supplier_term.</summary>
    public string AliasKind { get; private set; } = "synonym";

    public static readonly IReadOnlyList<string> Languages = ["ar", "en", "mixed"];
    public static readonly IReadOnlyList<string> Kinds =
        ["synonym", "abbreviation", "brand_term", "misspelling", "supplier_term"];

    public void MoveTo(Guid materialId) => MaterialId = materialId;

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static MaterialAlias Create(
        Guid id,
        TenantId tenantId,
        Guid materialId,
        string aliasText,
        string normalizedAlias,
        Guid? supplierPartyId = null,
        string? language = null,
        string? aliasKind = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Id cannot be empty.", nameof(id));

        tenantId.EnsureValid();

        if (string.IsNullOrWhiteSpace(aliasText) || string.IsNullOrWhiteSpace(normalizedAlias))
            throw new DomainRuleViolation("core.material_alias_invalid");

        var lang = string.IsNullOrWhiteSpace(language) ? "mixed" : language.Trim().ToLowerInvariant();
        var kind = string.IsNullOrWhiteSpace(aliasKind) ? "synonym" : aliasKind.Trim().ToLowerInvariant();
        if (!Languages.Contains(lang) || !Kinds.Contains(kind))
            throw new DomainRuleViolation("core.material_alias_invalid");

        return new MaterialAlias
        {
            Language = lang,
            AliasKind = kind,
            Id = id,
            TenantId = tenantId,
            MaterialId = materialId,
            AliasText = aliasText.Trim(),
            NormalizedAlias = normalizedAlias,
            SupplierPartyId = supplierPartyId == Guid.Empty ? null : supplierPartyId
        };
    }
}
