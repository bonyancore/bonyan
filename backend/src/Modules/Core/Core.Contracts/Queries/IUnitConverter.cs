using Construction.Kernel;

namespace Construction.Core.Contracts.Queries;

/// <summary>
/// The port Planning and Procurement use to convert quantities without touching CoreDbContext.
/// Implemented by UnitConverterAdapter over the tenant's units and unit_conversions.
/// </summary>
public interface IUnitConverter
{
    /// <summary>
    /// Converts <paramref name="qty"/> following BR-COR-02. Returns
    /// <c>core.unit_conversion_unavailable</c> when no path exists and
    /// <c>core.unit_not_found</c> when a code is unknown.
    /// </summary>
    Task<Result<decimal>> ConvertAsync(
        decimal qty,
        string fromCode,
        string toCode,
        Guid? materialId = null,
        CancellationToken ct = default);

    /// <summary>
    /// BR-COR-03: returns <c>core.quantity_precision_exceeded</c> when <paramref name="qty"/> has more
    /// decimals than the unit allows, and <c>core.unit_not_found</c> when the code is unknown.
    /// </summary>
    Task<Result> ValidatePrecisionAsync(decimal qty, string unitCode, CancellationToken ct = default);

    /// <summary>True when the code exists for this tenant and the unit is active.</summary>
    Task<bool> UnitExistsAsync(string code, CancellationToken ct = default);
}
