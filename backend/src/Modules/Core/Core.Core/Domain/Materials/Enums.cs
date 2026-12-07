namespace Construction.Core.Core.Domain.Materials;

public enum MaterialStatus { Active, PendingReview, Inactive, Merged }

public enum VolatilityClass { High, Medium, Low }

public enum AttributeDataType { Text, Number, Enum, Bool }

public static class MaterialEnumExtensions
{
    public static string ToDbValue(this MaterialStatus s) => s switch
    {
        MaterialStatus.Active => "active",
        MaterialStatus.PendingReview => "pending_review",
        MaterialStatus.Inactive => "inactive",
        MaterialStatus.Merged => "merged",
        _ => throw new ArgumentOutOfRangeException(nameof(s), s, null)
    };

    public static MaterialStatus ParseMaterialStatus(string v) => v switch
    {
        "active" => MaterialStatus.Active,
        "pending_review" => MaterialStatus.PendingReview,
        "inactive" => MaterialStatus.Inactive,
        "merged" => MaterialStatus.Merged,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown MaterialStatus: {v}")
    };

    public static string ToDbValue(this VolatilityClass c) => c switch
    {
        VolatilityClass.High => "high",
        VolatilityClass.Medium => "medium",
        VolatilityClass.Low => "low",
        _ => throw new ArgumentOutOfRangeException(nameof(c), c, null)
    };

    public static VolatilityClass ParseVolatilityClass(string v) => v switch
    {
        "high" => VolatilityClass.High,
        "medium" => VolatilityClass.Medium,
        "low" => VolatilityClass.Low,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown VolatilityClass: {v}")
    };

    public static string ToDbValue(this AttributeDataType t) => t switch
    {
        AttributeDataType.Text => "text",
        AttributeDataType.Number => "number",
        AttributeDataType.Enum => "enum",
        AttributeDataType.Bool => "bool",
        _ => throw new ArgumentOutOfRangeException(nameof(t), t, null)
    };

    public static AttributeDataType ParseAttributeDataType(string v) => v switch
    {
        "text" => AttributeDataType.Text,
        "number" => AttributeDataType.Number,
        "enum" => AttributeDataType.Enum,
        "bool" => AttributeDataType.Bool,
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, $"Unknown AttributeDataType: {v}")
    };
}
