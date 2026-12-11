using Construction.Core.Core.Domain;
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

    /// <summary>Applies an edit and returns the camelCase names of the fields that changed.</summary>
    public IReadOnlyList<string> UpdateDetails(
        string nameAr,
        string nameEn,
        string? specTextAr,
        string? specTextEn,
        string? standardRef,
        JsonDocument? specs,
        string? defaultPurchaseUnitCode,
        Guid? defaultCostCodeId,
        int? validityDaysOverride,
        string searchText)
    {
        if (Status == MaterialStatus.Merged)
            throw new DomainRuleViolation("core.material_invalid_transition");

        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.material_name_required");

        if (validityDaysOverride is < 1)
            throw new DomainRuleViolation("core.material_validity_invalid");

        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        var changed = new List<string>();
        void Set<T>(string field, T current, T next, Action<T> assign)
        {
            if (EqualityComparer<T>.Default.Equals(current, next)) return;
            assign(next);
            changed.Add(field);
        }

        Set("nameAr", NameAr, nameAr.Trim(), v => NameAr = v);
        Set("nameEn", NameEn, nameEn.Trim(), v => NameEn = v);
        Set("specTextAr", SpecTextAr, Clean(specTextAr), v => SpecTextAr = v);
        Set("specTextEn", SpecTextEn, Clean(specTextEn), v => SpecTextEn = v);
        Set("standardRef", StandardRef, Clean(standardRef), v => StandardRef = v);
        Set("defaultPurchaseUnitCode", DefaultPurchaseUnitCode,
            Clean(defaultPurchaseUnitCode)?.ToLowerInvariant(), v => DefaultPurchaseUnitCode = v);
        Set("defaultCostCodeId", DefaultCostCodeId,
            defaultCostCodeId == Guid.Empty ? null : defaultCostCodeId, v => DefaultCostCodeId = v);
        Set("validityDays", ValidityDaysOverride, validityDaysOverride, v => ValidityDaysOverride = v);

        var next = specs is null || specs.RootElement.ValueKind == JsonValueKind.Null ? JsonDocument.Parse("{}") : specs;
        if (!JsonElement.DeepEquals(Specs.RootElement, next.RootElement))
        {
            Specs = next;
            changed.Add("specs");
        }

        SearchText = searchText;
        if (changed.Count > 0) IsCustomized = true;
        return changed;
    }

    /// <summary>Keeps redirects one step long when the target of an earlier merge is merged again.</summary>
    public void RedirectMergedTo(Guid targetId)
    {
        if (Status != MaterialStatus.Merged)
            throw new DomainRuleViolation("core.material_invalid_transition");

        MergedIntoId = targetId;
    }

    /// <summary>Returns a merged material to the status it had before the merge (BR-COR-36 undo).</summary>
    public void UndoMerge(MaterialStatus previous)
    {
        if (Status != MaterialStatus.Merged || previous is not (MaterialStatus.Active or MaterialStatus.Inactive))
            throw new DomainRuleViolation("core.material_invalid_transition");

        Status = previous;
        MergedIntoId = null;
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
