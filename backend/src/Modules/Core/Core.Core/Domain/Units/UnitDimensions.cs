namespace Construction.Core.Core.Domain.Units;

/// <summary>
/// Allowed values for <see cref="Unit.Dimension"/> (Spec 02 §4.1.3).
/// Kept as string constants because the column is a plain text check constraint.
/// </summary>
public static class UnitDimensions
{
    public const string Length = "length";
    public const string Area = "area";
    public const string Volume = "volume";
    public const string Mass = "mass";
    public const string Count = "count";
    public const string Time = "time";
    public const string Lump = "lump";
    public const string Power = "power";
    public const string Other = "other";

    public static readonly IReadOnlyList<string> All =
    [
        Length, Area, Volume, Mass, Count, Time, Lump, Power, Other
    ];

    public static bool IsValid(string? value) =>
        value is not null && All.Contains(value, StringComparer.Ordinal);

    public static string Normalize(string value) => value.Trim().ToLowerInvariant();
}

/// <summary>Allowed values for <see cref="UnitConversion.Kind"/> (Spec 02 §4.1.4).</summary>
public static class UnitConversionKinds
{
    public const string Pack = "pack";
    public const string Density = "density";
    public const string Cross = "cross";

    public static readonly IReadOnlyList<string> All = [Pack, Density, Cross];

    public static bool IsValid(string? value) =>
        value is not null && All.Contains(value, StringComparer.Ordinal);

    public static string Normalize(string value) => value.Trim().ToLowerInvariant();
}
