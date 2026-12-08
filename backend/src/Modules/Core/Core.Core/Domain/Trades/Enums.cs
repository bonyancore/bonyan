namespace Construction.Core.Core.Domain.Trades;

/// <summary>Where a template item creates work packages (Spec 02 §4.3.5).</summary>
public enum TemplateItemScope
{
    Project,
    PerBuilding,
    PerFloor,
    PerZoneTypeArea
}

public enum CostCodeMode
{
    TradeDefaults,
    None
}

public static class TradeEnumExtensions
{
    public static string ToDbValue(this TemplateItemScope scope) => scope switch
    {
        TemplateItemScope.Project => "project",
        TemplateItemScope.PerBuilding => "per_building",
        TemplateItemScope.PerFloor => "per_floor",
        TemplateItemScope.PerZoneTypeArea => "per_zone_type_area",
        _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
    };

    public static TemplateItemScope ParseScope(string value) => value switch
    {
        "project" => TemplateItemScope.Project,
        "per_building" => TemplateItemScope.PerBuilding,
        "per_floor" => TemplateItemScope.PerFloor,
        "per_zone_type_area" => TemplateItemScope.PerZoneTypeArea,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, $"Unknown scope: {value}")
    };

    public static string ToDbValue(this CostCodeMode mode) => mode switch
    {
        CostCodeMode.TradeDefaults => "trade_defaults",
        CostCodeMode.None => "none",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null)
    };

    public static CostCodeMode ParseCostCodeMode(string value) => value switch
    {
        "trade_defaults" => CostCodeMode.TradeDefaults,
        "none" => CostCodeMode.None,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, $"Unknown cost code mode: {value}")
    };
}
