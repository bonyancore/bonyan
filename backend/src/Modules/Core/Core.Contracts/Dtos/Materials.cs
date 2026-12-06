using System.Text.Json;

namespace Construction.Core.Contracts.Dtos;

public sealed record CreateMaterialCategoryRequest(
    string Code, string NameAr, string NameEn, int ValidityDays,
    string VolatilityClass, int SortOrder,
    Guid? ParentId = null, Guid? TradeId = null,
    Guid? DefaultCostCodeId = null, string? DefaultUnitCode = null);

public sealed record UpdateMaterialCategoryRequest(
    string NameAr, string NameEn, int ValidityDays, int SortOrder,
    Guid? DefaultCostCodeId = null, string? DefaultUnitCode = null);

public sealed record MaterialCategorySummary(
    Guid Id, string Code, Guid? ParentId, string NameAr, string NameEn,
    int ValidityDays, string VolatilityClass, int SortOrder,
    Guid? DefaultCostCodeId, string? DefaultUnitCode,
    bool IsActive, bool IsCustomized, uint RowVersion);

public sealed record CreateCategoryAttributeRequest(
    string AttrKey, string NameAr, string NameEn, string DataType,
    bool IsRequired = false, bool IsMatchingKey = false, int SortOrder = 0,
    string? UnitCode = null, JsonDocument? EnumValues = null);

public sealed record UpdateCategoryAttributeRequest(
    string NameAr, string NameEn,
    bool IsRequired = false, bool IsMatchingKey = false, int SortOrder = 0,
    string? UnitCode = null, JsonDocument? EnumValues = null);

public sealed record CategoryAttributeSummary(
    Guid Id, Guid CategoryId, string AttrKey, string NameAr, string NameEn,
    string DataType, string? UnitCode, JsonDocument? EnumValues,
    bool IsRequired, bool IsMatchingKey, int SortOrder);

public sealed record CreateMaterialRequest(
    Guid CategoryId, string NameAr, string NameEn, string BaseUnitCode,
    string? SpecTextAr = null, string? SpecTextEn = null,
    string? StandardRef = null, JsonDocument? Specs = null,
    string? DefaultPurchaseUnitCode = null,
    Guid? DefaultCostCodeId = null, int? ValidityDaysOverride = null);

public sealed record MaterialSummary(
    Guid Id, string Code, Guid CategoryId, string NameAr, string NameEn,
    string BaseUnitCode, string? DefaultPurchaseUnitCode,
    string Status, int ValidityDays, bool IsStandard, uint RowVersion);

public sealed record MaterialDetail(
    Guid Id, string Code, Guid CategoryId, string NameAr, string NameEn,
    string? SpecTextAr, string? SpecTextEn, string? StandardRef,
    JsonDocument Specs, string BaseUnitCode, string? DefaultPurchaseUnitCode,
    Guid? DefaultCostCodeId, int ValidityDays,
    string Status, bool IsStandard, bool IsCustomized, uint RowVersion,
    List<AliasSummary> Aliases);

public sealed record AliasSummary(Guid Id, string AliasText, Guid? SupplierPartyId);

public sealed record AddAliasRequest(string AliasText, Guid? SupplierPartyId = null);
