namespace Construction.Core.Core.Domain.CostCodes;

/// <summary>Allowed values for <see cref="CostCode.Category"/> (Spec 02 §4.3.3).</summary>
public static class CostCodeCategories
{
    public const string Material = "material";
    public const string Labour = "labour";
    public const string Subcontract = "subcontract";
    public const string Equipment = "equipment";
    public const string Other = "other";

    public static readonly IReadOnlyList<string> All =
    [
        Material, Labour, Subcontract, Equipment, Other
    ];

    public static bool IsValid(string? value) =>
        value is not null && All.Contains(value, StringComparer.Ordinal);

    public static string Normalize(string value) => value.Trim().ToLowerInvariant();
}

/// <summary>Hierarchy bounds for the cost code tree (Spec 02 §4.3.3).</summary>
public static class CostCodeHierarchy
{
    public const int MaxLevel = 6;
    public const int MinLevel = 1;

    /// <summary>Path segment separator used by the dotted code, e.g. <c>07.M.010</c>.</summary>
    public const char PathSeparator = '.';
}
