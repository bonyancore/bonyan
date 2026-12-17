using Construction.Kernel;

namespace Construction.Core.Core.Domain.Units;

/// <summary>
/// Pure domain service that resolves a quantity conversion (BR-COR-02).
/// It holds no EF dependency: the caller loads the tenant's units and conversions
/// and hands them in (see UnitConverterAdapter in Infrastructure).
/// </summary>
/// <remarks>
/// Resolution order, exactly as BR-COR-02 states it:
/// <list type="number">
///   <item>same unit -> the quantity unchanged;</item>
///   <item>a direct row (from, to) for the material, then the general row;</item>
///   <item>the inverse row (to, from), material-specific then general;</item>
///   <item>same dimension, both with a base factor -> qty * from / to;</item>
///   <item>two hops through an intermediate unit;</item>
///   <item>no path -> <c>core.unit_conversion_unavailable</c>.</item>
/// </list>
/// Rounding happens once, on the final value, to the target unit's
/// <see cref="Unit.QuantityDecimals"/> + 2, and a non-zero quantity never collapses to zero.
/// </remarks>
public sealed class UnitConverter(
    IReadOnlyList<Unit> units,
    IReadOnlyList<UnitConversion> conversions)
{
    private readonly Dictionary<string, Unit> _byCode = BuildIndex(units);
    private readonly IReadOnlyList<UnitConversion> _conversions = conversions ?? [];

    /// <summary>
    /// Effective multiplier to the dimension's base unit. A base unit stores a null
    /// <see cref="Unit.ToBaseFactor"/> (it is the reference point), so it resolves to 1 —
    /// but only when another unit in the same dimension actually points at it. That keeps
    /// pack units like "bag", which also store a null factor, out of the base-factor path.
    /// </summary>
    private decimal? EffectiveBaseFactor(Unit unit)
    {
        if (unit.ToBaseFactor is { } factor)
            return factor;

        if (unit.BaseUnitCode is not null)
            return null;

        foreach (var candidate in _byCode.Values)
        {
            if (string.Equals(candidate.BaseUnitCode, unit.Code, StringComparison.Ordinal) &&
                string.Equals(candidate.Dimension, unit.Dimension, StringComparison.Ordinal))
            {
                return 1m;
            }
        }

        return null;
    }

    public Result<decimal> Convert(decimal qty, string fromCode, string toCode, Guid? materialId = null)
    {
        if (string.IsNullOrWhiteSpace(fromCode) || string.IsNullOrWhiteSpace(toCode))
            return Result.Failure<decimal>(Error.Validation(
                "core.unit_code_required", "Both unit codes are required."));

        var from = Normalize(fromCode);
        var to = Normalize(toCode);

        if (string.Equals(from, to, StringComparison.Ordinal))
            return Result.Success(qty);

        if (!_byCode.TryGetValue(from, out var fromUnit))
            return Result.Failure<decimal>(Error.Validation(
                "core.unit_not_found", $"Unit '{fromCode}' does not exist."));

        if (!_byCode.TryGetValue(to, out var toUnit))
            return Result.Failure<decimal>(Error.Validation(
                "core.unit_not_found", $"Unit '{toCode}' does not exist."));

        // Steps 2-6: one segment, either a conversion row or the shared base factor.
        if (TryResolveSegment(qty, from, to, materialId, out var direct))
            return Result.Success(Round(direct, toUnit.QuantityDecimals));

        // Step 7: two hops through an intermediate unit.
        foreach (var mid in _byCode.Keys)
        {
            if (string.Equals(mid, from, StringComparison.Ordinal) ||
                string.Equals(mid, to, StringComparison.Ordinal))
            {
                continue;
            }

            if (!TryResolveSegment(qty, from, mid, materialId, out var hop1))
                continue;

            if (!TryResolveSegment(hop1, mid, to, materialId, out var hop2))
                continue;

            return Result.Success(Round(hop2, toUnit.QuantityDecimals));
        }

        return Result.Failure<decimal>(Error.Validation(
            "core.unit_conversion_unavailable",
            $"No conversion path from '{fromCode}' to '{toCode}'."));
    }

    /// <summary>True when the unit code is known to this converter.</summary>
    public bool UnitExists(string code) =>
        !string.IsNullOrWhiteSpace(code) && _byCode.ContainsKey(Normalize(code));

    /// <summary>
    /// Resolves a single conversion segment: a conversion row first (material-specific
    /// before general, forward before inverse), then the shared base factor when both
    /// units sit in the same dimension. Nothing is rounded here, so a two-hop
    /// conversion only rounds once, at the end.
    /// </summary>
    private bool TryResolveSegment(decimal qty, string from, string to, Guid? materialId, out decimal result)
    {
        // BR-COR-02 resolution order:
        // (2) material-specific forward, (3) material-specific inverse,
        // (4) general forward or general inverse, (5) same dimension via to_base_factor.
        if (materialId.HasValue)
        {
            if (Find(from, to, materialId.Value) is { } matForward)
            {
                result = qty * matForward.Factor;
                return true;
            }

            if (Find(to, from, materialId.Value) is { } matInverse)
            {
                result = qty / matInverse.Factor;
                return true;
            }
        }

        if (Find(from, to, materialId: null) is { } genForward)
        {
            result = qty * genForward.Factor;
            return true;
        }

        if (Find(to, from, materialId: null) is { } genInverse)
        {
            result = qty / genInverse.Factor;
            return true;
        }

        if (_byCode.TryGetValue(from, out var fromUnit) &&
            _byCode.TryGetValue(to, out var toUnit) &&
            string.Equals(fromUnit.Dimension, toUnit.Dimension, StringComparison.Ordinal) &&
            EffectiveBaseFactor(fromUnit) is { } fromFactor &&
            EffectiveBaseFactor(toUnit) is { } toFactor)
        {
            result = qty * fromFactor / toFactor;
            return true;
        }

        result = 0m;
        return false;
    }

    private UnitConversion? Find(string from, string to, Guid? materialId)
    {
        foreach (var candidate in _conversions)
        {
            if (candidate.MaterialId == materialId &&
                string.Equals(candidate.FromUnitCode, from, StringComparison.Ordinal) &&
                string.Equals(candidate.ToUnitCode, to, StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string Normalize(string code) => code.Trim().ToLowerInvariant();

    private static Dictionary<string, Unit> BuildIndex(IReadOnlyList<Unit> units)
    {
        var index = new Dictionary<string, Unit>(StringComparer.Ordinal);
        if (units is null)
            return index;

        foreach (var unit in units)
        {
            index[unit.Code] = unit;
        }

        return index;
    }

    /// <summary>
    /// Rounds to <paramref name="quantityDecimals"/> + 2 places, away from zero.
    /// A non-zero quantity is never allowed to round down to zero.
    /// </summary>
    private static decimal Round(decimal value, int quantityDecimals)
    {
        var decimals = Math.Max(quantityDecimals, 0) + 2;
        var rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
        return value != 0m && rounded == 0m ? value : rounded;
    }
}
