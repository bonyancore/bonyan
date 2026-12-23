namespace Construction.Core.Contracts.Dtos;

public sealed record CreateUnitRequest(
    string Code,
    string NameAr,
    string NameEn,
    string Dimension,
    int SortOrder,
    int QuantityDecimals = 2,
    string? BaseUnitCode = null,
    decimal? ToBaseFactor = null,
    string? SymbolAr = null,
    string? SymbolEn = null);

public sealed record UpdateUnitRequest(
    string NameAr,
    string NameEn,
    int SortOrder,
    string? SymbolAr = null,
    string? SymbolEn = null);

public sealed record UnitSummary(
    Guid Id,
    string Code,
    string NameAr,
    string NameEn,
    string? SymbolAr,
    string? SymbolEn,
    string Dimension,
    string? BaseUnitCode,
    decimal? ToBaseFactor,
    int QuantityDecimals,
    bool IsSystem,
    bool IsActive,
    int SortOrder,
    uint RowVersion);

public sealed record CreateUnitConversionRequest(
    string FromUnitCode,
    string ToUnitCode,
    decimal Factor,
    string Kind,
    Guid? MaterialId = null,
    string? Note = null);

public sealed record UpdateUnitConversionRequest(
    decimal Factor,
    string? Note = null);

public sealed record UnitConversionSummary(
    Guid Id,
    string FromUnitCode,
    string ToUnitCode,
    decimal Factor,
    string Kind,
    Guid? MaterialId,
    string? Note,
    uint RowVersion);

public sealed record ConvertRequest(
    decimal Qty,
    string FromUnitCode,
    string ToUnitCode,
    Guid? MaterialId = null);

public sealed record ConvertResult(
    decimal Result,
    string FromUnitCode,
    string ToUnitCode,
    IReadOnlyList<string>? Path = null);
