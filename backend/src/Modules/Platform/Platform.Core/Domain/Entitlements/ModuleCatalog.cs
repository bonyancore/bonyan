using Construction.Kernel;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;

namespace Construction.Platform.Core.Domain.Entitlements;

/// <summary>
/// Global section in <c>platform.section_catalog</c> (Spec 17 §4.1, §4.3).
/// </summary>
public sealed class SectionCatalogItem
{
    private SectionCatalogItem() { }

    public string Code { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public int SortOrder { get; private set; }

    public static SectionCatalogItem Create(string code, string nameAr, string nameEn, int sortOrder)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Section code is required.");
        }

        return new SectionCatalogItem
        {
            Code = code.Trim().ToLowerInvariant(),
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            SortOrder = sortOrder
        };
    }
}

/// <summary>
/// Global module definition in <c>platform.module_catalog</c> (Spec 17 §4.1, §4.3).
/// </summary>
public sealed class ModuleCatalogItem
{
    private ModuleCatalogItem() { }

    public string Code { get; private set; } = default!;
    public string SectionCode { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public ModuleKind Kind { get; private set; }
    public string[] DependsOn { get; private set; } = [];
    public string[] Features { get; private set; } = [];
    public string Release { get; private set; } = "R1";
    public bool IsSellable { get; private set; }

    public bool IsFoundation => Kind == ModuleKind.Foundation;

    public static ModuleCatalogItem Create(
        string code,
        string sectionCode,
        string nameAr,
        string nameEn,
        ModuleKind kind,
        IEnumerable<string>? dependsOn,
        IEnumerable<string>? features,
        string release,
        bool isSellable)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(sectionCode))
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Module code and section code are required.");
        }

        // BR-CTL-01: Foundation modules cannot be sold separately.
        if (kind == ModuleKind.Foundation && isSellable)
        {
            throw new DomainRuleViolation(
                PlatformErrorCodes.FoundationModuleImmutable,
                "Foundation modules cannot be marked as sellable.");
        }

        return new ModuleCatalogItem
        {
            Code = code.Trim().ToLowerInvariant(),
            SectionCode = sectionCode.Trim().ToLowerInvariant(),
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            Kind = kind,
            DependsOn = (dependsOn ?? []).Select(d => d.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).OrderBy(d => d, StringComparer.Ordinal).ToArray(),
            Features = (features ?? []).Select(f => f.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).OrderBy(f => f, StringComparer.Ordinal).ToArray(),
            Release = release.Trim().ToUpperInvariant(),
            IsSellable = isSellable
        };
    }
}

/// <summary>
/// Plan bundle default mapping in <c>platform.plan_module_defaults</c> (Spec 17 §4.2, §4.3).
/// </summary>
public sealed class PlanModuleDefault
{
    public const string EmptyLimitsJson = "{}";

    private PlanModuleDefault() { }

    public string PlanCode { get; private set; } = default!;
    public string ModuleCode { get; private set; } = default!;
    public bool Included { get; private set; }
    public string LimitsJson { get; private set; } = EmptyLimitsJson;

    public static PlanModuleDefault Create(string planCode, string moduleCode, bool included, string? limitsJson = null)
    {
        if (string.IsNullOrWhiteSpace(planCode) || string.IsNullOrWhiteSpace(moduleCode))
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Plan code and module code are required.");
        }

        return new PlanModuleDefault
        {
            PlanCode = planCode.Trim().ToLowerInvariant(),
            ModuleCode = moduleCode.Trim().ToLowerInvariant(),
            Included = included,
            LimitsJson = string.IsNullOrWhiteSpace(limitsJson) ? EmptyLimitsJson : limitsJson.Trim()
        };
    }

    public void Update(bool included, string? limitsJson = null)
    {
        Included = included;
        LimitsJson = string.IsNullOrWhiteSpace(limitsJson) ? EmptyLimitsJson : limitsJson.Trim();
    }
}

/// <summary>
/// Authoritative Release 1 module catalogue seed data derived from Spec 17 §4.1–§4.2.
/// </summary>
public static class Release1ModuleCatalog
{
    public static readonly IReadOnlyList<SectionCatalogItem> Sections =
    [
        SectionCatalogItem.Create("foundation", "الأساسيات", "Foundation", 1),
        SectionCatalogItem.Create("tender", "المناقصات والتسعير", "Tender and Estimate", 2),
        SectionCatalogItem.Create("site", "الموقع والجودة", "Site and Quality", 3),
        SectionCatalogItem.Create("supply", "سلسلة الإمداد", "Supply Chain", 4),
        SectionCatalogItem.Create("commercial", "التجاري والمالي", "Commercial and Finance", 5),
        SectionCatalogItem.Create("learning", "المتابعة والتعلم", "Control and Learning", 6)
    ];

    public static readonly IReadOnlyList<ModuleCatalogItem> Modules =
    [
        // Foundation (always on, BR-CTL-01)
        ModuleCatalogItem.Create("platform", "foundation", "المنصة", "Platform", ModuleKind.Foundation, [], [], "R1", isSellable: false),
        ModuleCatalogItem.Create("core", "foundation", "البيانات الأساسية", "Core", ModuleKind.Foundation, ["platform"], [], "R1", isSellable: false),
        ModuleCatalogItem.Create("reporting_basic", "foundation", "التقارير الأساسية", "Basic Reporting", ModuleKind.Foundation, ["platform", "core"], [], "R1", isSellable: false),

        // Site and Quality (R1)
        ModuleCatalogItem.Create("planning", "site", "التخطيط والمتابعة", "Planning", ModuleKind.Module, ["core"], [], "R1", isSellable: true),
        ModuleCatalogItem.Create("docs", "site", "المستندات", "Documents", ModuleKind.Module, ["core"], [], "R1", isSellable: true),

        // Supply Chain (R1)
        ModuleCatalogItem.Create("procurement", "supply", "المشتريات", "Procurement", ModuleKind.Module, ["core"], [], "R1", isSellable: true),
        ModuleCatalogItem.Create("sourcing", "supply", "التوريد الآلي", "Sourcing", ModuleKind.Module, ["procurement"], [], "R1", isSellable: true),

        // Commercial and Finance (R1)
        ModuleCatalogItem.Create("cost", "commercial", "ضبط التكاليف", "Cost Control", ModuleKind.Module, ["core"], [], "R1", isSellable: true),
        ModuleCatalogItem.Create("contracts", "commercial", "العقود والمستخلصات", "Contracts", ModuleKind.Module, ["core"], [], "R1", isSellable: true),
        ModuleCatalogItem.Create("cash", "commercial", "التدفقات النقدية", "Cash Flow", ModuleKind.Module, ["cost"], [], "R1", isSellable: true),

        // Control and Learning (R1)
        ModuleCatalogItem.Create("closeout", "learning", "الإغلاق والتسليم", "Closeout", ModuleKind.Module, ["core"], [], "R1", isSellable: true)
    ];

    /// <summary>
    /// Plan bundle defaults for Release 1 modules per Spec 17 §4.2:
    /// - Starter: Foundation + planning, docs, procurement, cost, contracts
    /// - Growth: Starter + sourcing, cash
    /// - Enterprise: Growth (plus future R2 modules when introduced)
    /// </summary>
    public static readonly IReadOnlyList<PlanModuleDefault> PlanDefaults = BuildPlanDefaults();

    private static readonly Dictionary<string, ModuleCatalogItem> ModulesByCode =
        Modules.ToDictionary(m => m.Code, StringComparer.OrdinalIgnoreCase);

    public static bool IsFoundationModule(string? moduleCode) =>
        !string.IsNullOrWhiteSpace(moduleCode)
        && ModulesByCode.TryGetValue(moduleCode.Trim(), out var item)
        && item.IsFoundation;

    public static ModuleCatalogItem? FindModule(string? moduleCode) =>
        !string.IsNullOrWhiteSpace(moduleCode) && ModulesByCode.TryGetValue(moduleCode.Trim(), out var item)
            ? item
            : null;

    private static List<PlanModuleDefault> BuildPlanDefaults()
    {
        var starterIncluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "platform", "core", "reporting_basic",
            "planning", "docs", "procurement", "cost", "contracts", "closeout"
        };

        var growthIncluded = new HashSet<string>(starterIncluded, StringComparer.OrdinalIgnoreCase)
        {
            "sourcing", "cash"
        };

        var enterpriseIncluded = new HashSet<string>(growthIncluded, StringComparer.OrdinalIgnoreCase);

        var rows = new List<PlanModuleDefault>();
        foreach (var (planCode, includedSet) in new[]
                 {
                     ("starter", starterIncluded),
                     ("growth", growthIncluded),
                     ("enterprise", enterpriseIncluded)
                 })
        {
            foreach (var module in Modules)
            {
                rows.Add(PlanModuleDefault.Create(planCode, module.Code, includedSet.Contains(module.Code)));
            }
        }

        return rows;
    }
}
