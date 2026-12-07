using System.Text.Json;
using System.Text.RegularExpressions;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Materials;

/// <summary>One entry of a category's specs schema (Spec 02 §4.5: core.material_category_attributes).</summary>
public sealed partial class CategoryAttributeDefinition : ITenantScopedEntity, IAuditableEntity
{
    private CategoryAttributeDefinition() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid CategoryId { get; private set; }
    public string AttrKey { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public AttributeDataType DataType { get; private set; }
    public string? UnitCode { get; private set; }

    /// <summary>Allowed values for an enum attribute: <c>[{value, name_ar, name_en}]</c>.</summary>
    public JsonDocument? EnumValues { get; private set; }

    public bool IsRequired { get; private set; }
    public bool IsMatchingKey { get; private set; }
    public int SortOrder { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    [GeneratedRegex("^[a-z][a-z0-9_]*$")]
    private static partial Regex SnakeCase();

    public static CategoryAttributeDefinition Create(
        Guid id,
        TenantId tenantId,
        Guid categoryId,
        string attrKey,
        string nameAr,
        string nameEn,
        AttributeDataType dataType,
        bool isRequired,
        bool isMatchingKey,
        int sortOrder,
        string? unitCode = null,
        JsonDocument? enumValues = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Id cannot be empty.", nameof(id));

        tenantId.EnsureValid();

        if (categoryId == Guid.Empty)
            throw new ArgumentException("CategoryId cannot be empty.", nameof(categoryId));

        var key = attrKey?.Trim() ?? string.Empty;
        if (!SnakeCase().IsMatch(key))
            throw new DomainRuleViolation("core.material_attribute_invalid");

        var attribute = new CategoryAttributeDefinition
        {
            Id = id,
            TenantId = tenantId,
            CategoryId = categoryId,
            AttrKey = key,
            DataType = dataType,
            IsMatchingKey = isMatchingKey
        };
        attribute.Apply(nameAr, nameEn, isRequired, isMatchingKey, sortOrder, unitCode, enumValues);
        return attribute;
    }

    /// <summary>
    /// <c>[{value, name_ar, name_en}]</c>: a non-empty array whose entries each carry a distinct,
    /// non-blank string <c>value</c> and non-blank <c>name_ar</c> / <c>name_en</c>.
    /// </summary>
    private static bool IsValidEnumList(JsonDocument? enumValues)
    {
        if (enumValues is null
            || enumValues.RootElement.ValueKind != JsonValueKind.Array
            || enumValues.RootElement.GetArrayLength() == 0)
        {
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in enumValues.RootElement.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object
                || !TryGetText(entry, "value", out var value)
                || !TryGetText(entry, "name_ar", out _)
                || !TryGetText(entry, "name_en", out _)
                || !seen.Add(value))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryGetText(JsonElement entry, string name, out string text)
    {
        text = string.Empty;
        if (!entry.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
            return false;

        text = property.GetString() ?? string.Empty;
        return !string.IsNullOrWhiteSpace(text);
    }

    public void Update(
        string nameAr,
        string nameEn,
        bool isRequired,
        bool isMatchingKey,
        int sortOrder,
        string? unitCode,
        JsonDocument? enumValues) =>
        Apply(nameAr, nameEn, isRequired, isMatchingKey, sortOrder, unitCode, enumValues);

    private void Apply(
        string nameAr,
        string nameEn,
        bool isRequired,
        bool isMatchingKey,
        int sortOrder,
        string? unitCode,
        JsonDocument? enumValues)
    {
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.material_name_required");

        // System.Text.Json turns a JSON null into a JsonDocument of kind Null, not into null.
        if (enumValues?.RootElement.ValueKind == JsonValueKind.Null)
            enumValues = null;

        if (DataType == AttributeDataType.Enum)
        {
            if (!IsValidEnumList(enumValues))
                throw new DomainRuleViolation("core.material_attribute_invalid");
        }
        else if (enumValues is not null)
        {
            throw new DomainRuleViolation("core.material_attribute_invalid");
        }

        if (DataType != AttributeDataType.Number && !string.IsNullOrWhiteSpace(unitCode))
            throw new DomainRuleViolation("core.material_attribute_invalid");

        NameAr = nameAr.Trim();
        NameEn = nameEn.Trim();
        IsRequired = isRequired;
        IsMatchingKey = isMatchingKey;
        SortOrder = sortOrder;
        UnitCode = string.IsNullOrWhiteSpace(unitCode) ? null : unitCode.Trim().ToLowerInvariant();
        EnumValues = enumValues;
    }
}
