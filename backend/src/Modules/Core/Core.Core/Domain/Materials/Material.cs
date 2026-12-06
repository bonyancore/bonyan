using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Materials;

/// <summary>
/// Material master record (Spec 02 §4.5: core.materials).
/// <c>searchText</c> is computed by the caller using <see cref="MaterialNormalization"/>;
/// specs validation (BR-COR-34) happens in the service before <see cref="Create"/>.
/// </summary>
public sealed class Material : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private Material() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string Code { get; private set; } = default!;
    public Guid CategoryId { get; private set; }
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public string? SpecTextAr { get; private set; }
    public string? SpecTextEn { get; private set; }
    public string? StandardRef { get; private set; }
    public JsonDocument Specs { get; private set; } = default!;
    public string BaseUnitCode { get; private set; } = default!;
    public string? DefaultPurchaseUnitCode { get; private set; }
    public Guid? TradeId { get; private set; }
    public Guid? DefaultCostCodeId { get; private set; }
    public int? ValidityDaysOverride { get; private set; }
    public string SearchText { get; private set; } = default!;
    public MaterialStatus Status { get; private set; }
    public Guid? MergedIntoId { get; private set; }
    public bool IsStandard { get; private set; }
    public string? SeedKey { get; private set; }
    public bool IsCustomized { get; private set; }

    // IConcurrencyVersioned
    public uint RowVersion { get; set; }

    // IAuditableEntity
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static Material Create(
        Guid id,
        TenantId tenantId,
        string code,
        Guid categoryId,
        string nameAr,
        string nameEn,
        string baseUnitCode,
        string searchText,
        bool requiresReview,
        string? specTextAr = null,
        string? specTextEn = null,
        string? standardRef = null,
        JsonDocument? specs = null,
        string? defaultPurchaseUnitCode = null,
        Guid? tradeId = null,
        Guid? defaultCostCodeId = null,
        int? validityDaysOverride = null,
        string? seedKey = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Id cannot be empty.", nameof(id));

        tenantId.EnsureValid();

        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Code is required.", nameof(code));

        if (categoryId == Guid.Empty)
            throw new ArgumentException("CategoryId cannot be empty.", nameof(categoryId));

        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.material_name_required");

        if (string.IsNullOrWhiteSpace(baseUnitCode))
            throw new ArgumentException("BaseUnitCode is required.", nameof(baseUnitCode));

        if (validityDaysOverride.HasValue && validityDaysOverride.Value < 1)
            throw new DomainRuleViolation("core.material_validity_invalid");

        var hasSeed = !string.IsNullOrWhiteSpace(seedKey);

        return new Material
        {
            Id = id,
            TenantId = tenantId,
            Code = code.Trim(),
            CategoryId = categoryId,
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            SpecTextAr = string.IsNullOrWhiteSpace(specTextAr) ? null : specTextAr.Trim(),
            SpecTextEn = string.IsNullOrWhiteSpace(specTextEn) ? null : specTextEn.Trim(),
            StandardRef = string.IsNullOrWhiteSpace(standardRef) ? null : standardRef.Trim(),
            Specs = specs is null || specs.RootElement.ValueKind == JsonValueKind.Null
                ? JsonDocument.Parse("{}")
                : specs,
            BaseUnitCode = baseUnitCode.Trim().ToLowerInvariant(),
            DefaultPurchaseUnitCode = string.IsNullOrWhiteSpace(defaultPurchaseUnitCode)
                ? null
                : defaultPurchaseUnitCode.Trim().ToLowerInvariant(),
            TradeId = tradeId == Guid.Empty ? null : tradeId,
            DefaultCostCodeId = defaultCostCodeId == Guid.Empty ? null : defaultCostCodeId,
            ValidityDaysOverride = validityDaysOverride,
            SearchText = searchText ?? string.Empty,
            Status = requiresReview ? MaterialStatus.PendingReview : MaterialStatus.Active,
            IsStandard = hasSeed,
            SeedKey = hasSeed ? seedKey!.Trim() : null,
            IsCustomized = !hasSeed
        };
    }

    public void Approve()
    {
        if (Status != MaterialStatus.PendingReview)
            throw new DomainRuleViolation("core.material_invalid_transition");

        Status = MaterialStatus.Active;
    }

    public void Deactivate()
    {
        if (Status != MaterialStatus.Active)
            throw new DomainRuleViolation("core.material_invalid_transition");

        Status = MaterialStatus.Inactive;
    }

    public void Reactivate()
    {
        if (Status != MaterialStatus.Inactive)
            throw new DomainRuleViolation("core.material_invalid_transition");

        Status = MaterialStatus.Active;
    }

    public void MarkMerged(Guid mergedIntoId)
    {
        if (Status == MaterialStatus.Merged)
            throw new DomainRuleViolation("core.material_already_merged");

        Status = MaterialStatus.Merged;
        MergedIntoId = mergedIntoId;
    }
}
