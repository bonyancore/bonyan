using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Trades;
using Construction.Core.Core.Domain.WorkPackages;

namespace Construction.Core.Core.Domain.Seeding;

public sealed record SeedUnit(
    string Code, string NameEn, string NameAr, string Dimension, string? BaseUnitCode = null, decimal? ToBaseFactor = null, int QuantityDecimals = 2);

public sealed record SeedCostCode(string Suffix, string NameEn, string NameAr);

public sealed record SeedTrade(
    string Code, string NameEn, string NameAr, string UnitCode, string? SecondaryUnitCode,
    ProgressMethod Method, IReadOnlyList<SeedCostCode> CostCodes)
{
    public bool IsOptional => string.CompareOrdinal(Code, "20") >= 0;

    public bool IsTimeRelated => Code == "19";
}

/// <summary>One activity of a default trade, handed to Planning when it seeds a schedule (§4.3.2).</summary>
public sealed record SeedActivity(string NameEn, string NameAr);

public sealed record SeedTemplateItem(string TradeCode, TemplateItemScope Scope, bool IncludeByDefault = true);

public sealed record SeedTemplate(
    string Code, string NameEn, string NameAr, ProjectType ProjectType, IReadOnlyList<SeedTemplateItem> Items);

/// <summary>
/// Seed version 1 of the units, trades, cost codes and trade templates of Spec 02
/// (§4.1.3, §4.3.5, §4.3.6).
/// </summary>
public static class SeedCatalog
{
    public const int Version = 1;

    /// <summary>Level 2 of the cost code tree: one node per category letter used by the trade.</summary>
    public static readonly IReadOnlyDictionary<char, (string Category, string NameEn, string NameAr)> Categories =
        new Dictionary<char, (string, string, string)>
        {
            ['M'] = (CostCodeCategories.Material, "Materials", "مواد"),
            ['L'] = (CostCodeCategories.Labour, "Labour", "عمالة"),
            ['S'] = (CostCodeCategories.Subcontract, "Subcontract", "مقاولو الباطن"),
            ['E'] = (CostCodeCategories.Equipment, "Equipment", "معدات"),
            ['O'] = (CostCodeCategories.Other, "Other", "أخرى")
        };

    /// <summary>Every trade also gets this postable leaf unless it lists its own O.010.</summary>
    public static readonly SeedCostCode Miscellaneous = new("O.010", "Other / miscellaneous", "أخرى / متنوعة");

    public static readonly IReadOnlyList<SeedUnit> Units =
    [
        new("m", "Metre", "متر", "length"),
        new("cm", "Centimetre", "سنتيمتر", "length", "m", 0.01m),
        new("mm", "Millimetre", "مليمتر", "length", "m", 0.001m),
        new("km", "Kilometre", "كيلومتر", "length", "m", 1000m),
        new("m2", "Square metre", "متر مربع", "area"),
        new("m3", "Cubic metre", "متر مكعب", "volume", QuantityDecimals: 3),
        new("l", "Litre", "لتر", "volume", "m3", 0.001m),
        new("kg", "Kilogram", "كيلوجرام", "mass"),
        new("t", "Tonne", "طن", "mass", "kg", 1000m),
        new("ea", "Each", "عدد", "count", QuantityDecimals: 0),
        new("pt", "Point", "نقطة", "count", QuantityDecimals: 0),
        new("set", "Set", "طقم", "count"),
        new("pc", "Piece", "قطعة", "count"),
        new("unit", "Unit", "وحدة", "count"),
        new("bag", "Bag", "كيس", "count"),
        new("roll", "Roll", "لفة", "count"),
        new("drum", "Drum", "برميل", "count"),
        new("pallet", "Pallet", "بالتة", "count"),
        new("sheet", "Sheet", "لوح", "count"),
        new("bar", "Bar", "سيخ", "count"),
        new("panel", "Panel", "لوحة", "count"),
        new("day", "Day", "يوم", "time"),
        new("week", "Week", "أسبوع", "time", "day", 7m),
        new("month", "Month", "شهر", "time", "day", 30m),
        new("hour", "Hour", "ساعة", "time", "day", 0.04166667m),
        new("ls", "Lump sum", "مقطوعية", "lump"),
        new("kw", "Kilowatt", "كيلوواط", "power"),
        new("tr", "Ton of refrigeration", "طن تبريد", "power", "kw", 3.51685m),
        new("ha", "Hectare", "هكتار", "area", "m2", 10000m),
        new("ft", "Foot", "قدم", "length", "m", 0.3048m),
        new("in", "Inch", "بوصة", "length", "m", 0.0254m),
        new("yd", "Yard", "ياردة", "length", "m", 0.9144m),
        new("ml", "Millilitre", "ملليلتر", "volume", "m3", 0.000001m),
        new("gal", "Gallon", "جالون", "volume", "m3", 0.00378541m),
        new("g", "Gram", "جرام", "mass", "kg", 0.001m),
        new("lb", "Pound", "رطل", "mass", "kg", 0.45359237m),
        new("ton_us", "Short ton", "طن أمريكي", "mass", "kg", 907.18474m),
        new("box", "Box", "صندوق", "count", QuantityDecimals: 0),
        new("carton", "Carton", "كرتونة", "count", QuantityDecimals: 0),
        new("bundle", "Bundle", "ربطة", "count", QuantityDecimals: 0),
    ];

    public static readonly IReadOnlyList<SeedTrade> Trades =
    [
        new("01", "Site preparation and excavation", "تجهيز الموقع والحفر", "m3", null, ProgressMethod.Quantity,
        [
            new("M.010", "Backfill and fill material", "مواد ردم"),
            new("L.010", "Excavation labour", "عمالة حفر"),
            new("S.010", "Excavation and hauling subcontract", "مقاول حفر ونقل"),
            new("E.010", "Excavator and loader hire", "إيجار حفار ولودر"),
            new("E.020", "Dewatering", "نزح مياه"),
        ]),
        new("02", "Foundations", "الأساسات", "m3", "t", ProgressMethod.Quantity,
        [
            new("M.010", "Ready-mix concrete", "خرسانة جاهزة"),
            new("M.020", "Reinforcement steel", "حديد تسليح"),
            new("M.030", "Formwork materials", "مواد شدات"),
            new("L.010", "Steel fixing and casting labour", "عمالة تسليح وصب"),
            new("S.010", "Piling subcontract", "مقاول خوازيق"),
        ]),
        new("03", "Concrete structure", "الهيكل الخرساني", "m3", "t", ProgressMethod.Quantity,
        [
            new("M.010", "Ready-mix concrete", "خرسانة جاهزة"),
            new("M.020", "Reinforcement steel", "حديد تسليح"),
            new("M.030", "Formwork and shuttering", "شدات وسقالات"),
            new("L.010", "Structure labour", "عمالة هيكل"),
            new("S.010", "Formwork subcontract", "مقاول نجارة مسلح"),
            new("E.010", "Concrete pump hire", "إيجار طلمبة خرسانة"),
        ]),
        new("04", "Masonry", "المباني", "m2", "m3", ProgressMethod.Quantity,
        [
            new("M.010", "Bricks and blocks", "طوب وبلوك"),
            new("M.020", "Mortar materials", "مواد مونة"),
            new("L.010", "Mason labour", "عمالة مباني"),
            new("S.010", "Masonry subcontract", "مقاول مباني"),
        ]),
        new("05", "Plastering", "المحارة", "m2", null, ProgressMethod.Quantity,
        [
            new("M.010", "Cement, sand and lime", "أسمنت ورمل وجير"),
            new("M.020", "Plaster mesh and beads", "شبك وزوايا"),
            new("L.010", "Plastering labour", "عمالة محارة"),
            new("S.010", "Plastering subcontract", "مقاول محارة"),
        ]),
        new("06", "Waterproofing and insulation", "العزل", "m2", null, ProgressMethod.Quantity,
        [
            new("M.010", "Waterproofing membranes", "رولات عزل"),
            new("M.020", "Thermal insulation boards", "ألواح عزل حراري"),
            new("L.010", "Application labour", "عمالة عزل"),
            new("S.010", "Waterproofing subcontract", "مقاول عزل"),
        ]),
        new("07", "Plumbing and drainage", "السباكة والصرف", "pt", "m", ProgressMethod.Stage,
        [
            new("M.010", "Supply pipes and fittings", "مواسير وتوصيلات تغذية"),
            new("M.020", "Drainage pipes uPVC", "مواسير صرف"),
            new("M.030", "Sanitary fixtures", "أدوات صحية"),
            new("L.010", "Plumbing labour", "عمالة سباكة"),
            new("S.010", "Plumbing subcontract", "مقاول سباكة"),
            new("E.010", "Test pumps and tools", "معدات اختبار"),
        ]),
        new("08", "Electrical", "الكهرباء", "pt", "m", ProgressMethod.Stage,
        [
            new("M.010", "Cables and wires", "كابلات وأسلاك"),
            new("M.020", "Conduits and trunking", "مواسير وحوامل كابلات"),
            new("M.030", "Panels and breakers", "لوحات وقواطع"),
            new("M.040", "Lighting and accessories", "إنارة وإكسسوارات"),
            new("L.010", "Electrical labour", "عمالة كهرباء"),
            new("S.010", "Electrical subcontract", "مقاول كهرباء"),
        ]),
        new("09", "HVAC", "التكييف والتهوية", "unit", "kw", ProgressMethod.Stage,
        [
            new("M.010", "AC units and chillers", "وحدات تكييف وشيلر"),
            new("M.020", "Ducts and insulation", "مجاري هواء وعزل"),
            new("M.030", "Pipes and fittings", "مواسير وتوصيلات"),
            new("L.010", "HVAC labour", "عمالة تكييف"),
            new("S.010", "HVAC subcontract", "مقاول تكييف"),
        ]),
        new("10", "Fire fighting and alarm", "مكافحة الحريق", "pt", "set", ProgressMethod.Stage,
        [
            new("M.010", "Sprinklers and pipes", "رشاشات ومواسير"),
            new("M.020", "Alarm devices and panels", "أجهزة إنذار ولوحات"),
            new("M.030", "Extinguishers and hose reels", "طفايات وخراطيم"),
            new("L.010", "Installation labour", "عمالة تركيب"),
            new("S.010", "Fire system subcontract", "مقاول مكافحة حريق"),
        ]),
        new("11", "Flooring and tiles", "البلاط والسيراميك", "m2", null, ProgressMethod.Quantity,
        [
            new("M.010", "Ceramic and porcelain tiles", "سيراميك وبورسلين"),
            new("M.020", "Marble and granite", "رخام وجرانيت"),
            new("M.030", "Adhesives and grout", "لاصق ومونة"),
            new("L.010", "Tiling labour", "عمالة بلاط"),
            new("S.010", "Flooring subcontract", "مقاول أرضيات"),
        ]),
        new("12", "Painting", "الدهانات", "m2", null, ProgressMethod.Quantity,
        [
            new("M.010", "Paints and primers", "دهانات ومعجون"),
            new("M.020", "Decorative finishes", "دهانات ديكور"),
            new("L.010", "Painting labour", "عمالة دهانات"),
            new("S.010", "Painting subcontract", "مقاول دهانات"),
        ]),
        new("13", "Carpentry and doors", "النجارة والأبواب", "pc", "m2", ProgressMethod.Quantity,
        [
            new("M.010", "Doors and frames", "أبواب وحلوق"),
            new("M.020", "Wood and boards", "أخشاب وألواح"),
            new("M.030", "Hardware and locks", "أكسسوارات وأقفال"),
            new("L.010", "Carpentry labour", "عمالة نجارة"),
            new("S.010", "Carpentry subcontract", "مقاول نجارة"),
        ]),
        new("14", "Aluminium and glazing", "الألمنيوم والزجاج", "m2", null, ProgressMethod.Quantity,
        [
            new("M.010", "Aluminium profiles", "قطاعات ألمنيوم"),
            new("M.020", "Glass", "زجاج"),
            new("M.030", "Sealants and accessories", "سيليكون وإكسسوارات"),
            new("S.010", "Aluminium and glazing subcontract", "مقاول ألمنيوم وزجاج"),
        ]),
        new("15", "Metalwork", "الأعمال المعدنية", "t", "m", ProgressMethod.Quantity,
        [
            new("M.010", "Structural and misc steel", "حديد إنشائي ومشغولات"),
            new("M.020", "Handrails and gates", "درابزين وبوابات"),
            new("L.010", "Fabrication labour", "عمالة تصنيع"),
            new("S.010", "Metalwork subcontract", "مقاول أعمال معدنية"),
        ]),
        new("16", "Elevators", "المصاعد", "unit", null, ProgressMethod.Stage,
        [
            new("M.010", "Elevator equipment supply", "توريد مصاعد"),
            new("S.010", "Elevator installation subcontract", "مقاول تركيب مصاعد"),
        ]),
        new("17", "External works and landscaping", "الأعمال الخارجية واللاندسكيب", "m2", null, ProgressMethod.Quantity,
        [
            new("M.010", "Paving and kerbs", "بلاط انترلوك وبردورات"),
            new("M.020", "Plants and soil", "نباتات وتربة"),
            new("M.030", "Irrigation", "ري"),
            new("L.010", "External labour", "عمالة أعمال خارجية"),
            new("S.010", "Landscaping subcontract", "مقاول تنسيق موقع"),
        ]),
        new("18", "Finishing, cleaning, snags", "التشطيبات والتنظيف", "ls", "m2", ProgressMethod.Milestone,
        [
            new("M.010", "Finishing materials", "مواد تشطيب"),
            new("L.010", "Snagging labour", "عمالة تسليم"),
            new("S.010", "Cleaning subcontract", "مقاول نظافة"),
        ]),
        new("19", "Preliminaries and site overheads", "التكاليف العامة للموقع", "month", null, ProgressMethod.Milestone,
        [
            new("L.010", "Site staff salaries", "مرتبات طاقم الموقع"),
            new("E.010", "Site office, cabins and fencing", "مكاتب وسور موقع"),
            new("E.020", "Cranes and hoists", "أوناش ورافعات"),
            new("O.010", "Utilities", "مرافق مؤقتة"),
            new("O.020", "Insurance and permits", "تأمينات وتصاريح"),
            new("O.030", "Safety and PPE", "سلامة ومهمات وقاية"),
            new("O.040", "Site transport", "نقل وانتقالات"),
        ]),
        new("20", "Roads and asphalt", "الطرق والأسفلت", "m2", "t", ProgressMethod.Quantity,
        [
            new("M.010", "Asphalt", "أسفلت"),
            new("M.020", "Aggregate base", "ركام"),
            new("S.010", "Paving subcontract", "مقاول رصف"),
        ]),
        new("21", "Utility networks", "شبكات المرافق", "m", null, ProgressMethod.Quantity,
        [
            new("M.010", "Water and sewer pipes", "مواسير مياه وصرف"),
            new("M.020", "Cables and ducts", "كابلات ومجاري"),
            new("S.010", "Network subcontract", "مقاول شبكات"),
        ]),
        new("22", "Temporary works and scaffolding", "الأعمال المؤقتة والسقالات", "m2", "month", ProgressMethod.Quantity,
        [
            new("E.010", "Scaffolding hire", "إيجار سقالات"),
            new("S.010", "Temporary works subcontract", "مقاول أعمال مؤقتة"),
        ]),
    ];

    /// <summary>
    /// 3 to 5 default activities per trade (Spec 02 §4.3.2). Plumbing follows the worked example in the spec.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<SeedActivity>> TradeActivities =
        new Dictionary<string, IReadOnlyList<SeedActivity>>(StringComparer.Ordinal)
        {
            ["01"] =
            [
                new("Site clearing and levelling", "تسوية وتنظيف الموقع"),
                new("Excavation to formation level", "الحفر حتى المنسوب"),
                new("Backfilling and compaction", "الردم والدمك"),
                new("Dewatering", "نزح المياه")
            ],
            ["02"] =
            [
                new("Setting out", "توقيع المحاور"),
                new("Excavation and blinding", "الحفر والخرسانة العادية"),
                new("Piling", "الخوازيق"),
                new("Reinforcement and formwork", "التسليح والشدات"),
                new("Casting and curing", "الصب والمعالجة")
            ],
            ["03"] =
            [
                new("Columns and shear walls", "الأعمدة والحوائط"),
                new("Beams and slabs", "الكمرات والبلاطات"),
                new("Stairs", "السلالم"),
                new("Curing and striking formwork", "المعالجة وفك الشدات")
            ],
            ["04"] =
            [
                new("Setting out openings", "توقيع الفتحات"),
                new("Blockwork", "بناء البلوك"),
                new("Lintels and beams", "الأعتاب والكمرات"),
                new("Curing", "المعالجة")
            ],
            ["05"] =
            [
                new("Surface preparation", "تجهيز الأسطح"),
                new("First coat (spatter dash)", "الطرطشة"),
                new("Second coat and smoothing", "البطانة والتسوية"),
                new("Finishing and curing", "التشطيب والمعالجة")
            ],
            ["06"] =
            [
                new("Surface preparation", "تجهيز السطح"),
                new("Primer and membrane", "البرايمر والعزل"),
                new("Protection layer", "طبقة الحماية"),
                new("Water ponding test", "اختبار الغمر")
            ],
            ["07"] =
            [
                new("First-fix drainage", "تأسيس شبكة الصرف"),
                new("First-fix supply", "تأسيس شبكة التغذية"),
                new("Pressure test", "اختبار الضغط"),
                new("Fixtures", "تركيب الأدوات الصحية"),
                new("Final test", "الاختبار النهائي")
            ],
            ["08"] =
            [
                new("Conduits and boxes", "تأسيس المواسير والعلب"),
                new("Cable pulling", "سحب الكابلات"),
                new("Panel installation", "تركيب اللوحات"),
                new("Fixtures and testing", "تركيب الإنارة والاختبار")
            ],
            ["09"] =
            [
                new("Duct installation", "تركيب مجاري الهواء"),
                new("Pipe installation", "تركيب المواسير"),
                new("Equipment setting", "تركيب المعدات"),
                new("Testing and balancing", "الاختبار والموازنة")
            ],
            ["10"] =
            [
                new("Pipes and sprinklers", "تركيب المواسير والرشاشات"),
                new("Alarm devices", "تركيب أجهزة الإنذار"),
                new("Testing and commissioning", "الاختبار والتشغيل")
            ],
            ["11"] =
            [
                new("Screed and levelling", "الأرضيات والتسوية"),
                new("Tile laying", "تركيب البلاط"),
                new("Grouting and cleaning", "التعشيق والتنظيف")
            ],
            ["12"] =
            [
                new("Surface preparation", "تجهيز الأسطح"),
                new("Primer coat", "طبقة الأساس"),
                new("Finish coats", "طبقات الدهان النهائية")
            ],
            ["13"] =
            [
                new("Frame fixing", "تركيب الحلوق"),
                new("Door hanging", "تركيب الأبواب"),
                new("Hardware and adjustment", "الأكسسوارات والضبط")
            ],
            ["14"] =
            [
                new("Frame installation", "تركيب القطاعات"),
                new("Glazing", "تركيب الزجاج"),
                new("Sealing", "السيليكون والعزل")
            ],
            ["15"] =
            [
                new("Fabrication", "التصنيع"),
                new("Installation", "التركيب"),
                new("Painting and touch-up", "الدهان والتشطيب")
            ],
            ["16"] =
            [
                new("Shaft preparation", "تجهيز بئر المصعد"),
                new("Installation", "التركيب"),
                new("Testing and handover", "الاختبار والتسليم")
            ],
            ["17"] =
            [
                new("Sub-base and kerbs", "الأساس والبردورات"),
                new("Paving", "الرصف"),
                new("Planting and irrigation", "الزراعة والري")
            ],
            ["18"] =
            [
                new("Snagging", "تسجيل الملاحظات"),
                new("Minor works and touch-up", "أعمال صغيرة وتشطيب"),
                new("Cleaning and handover", "التنظيف والتسليم")
            ],
            ["19"] =
            [
                new("Site mobilisation", "تجهيز الموقع"),
                new("Temporary utilities", "المرافق المؤقتة"),
                new("Site overheads", "المصاريف العامة للموقع")
            ],
            ["20"] =
            [
                new("Subgrade and base", "الأساس والركام"),
                new("Asphalt laying", "فرد الأسفلت"),
                new("Compaction and testing", "الدمك والاختبار")
            ],
            ["21"] =
            [
                new("Trenching", "الحفر"),
                new("Pipe and cable laying", "تركيب المواسير والكابلات"),
                new("Backfill and testing", "الردم والاختبار")
            ],
            ["22"] =
            [
                new("Scaffolding erection", "تركيب السقالات"),
                new("Monitoring", "المراقبة"),
                new("Dismantling", "الفك")
            ]
        };

    public static readonly IReadOnlyList<SeedTemplate> Templates =
    [
        new("RES", "Residential", "سكني", ProjectType.Residential, Residential(liftsByDefault: false)),
        new("COM", "Commercial", "تجاري وإداري", ProjectType.Commercial, Residential(liftsByDefault: true)),
        new("INF", "Infrastructure", "بنية تحتية", ProjectType.Infrastructure,
            ProjectScoped("01", "02", "03", "06", "08", "15", "17", "19", "20", "21", "22")),
        new("FIT", "Fit-out", "تشطيبات", ProjectType.FitOut,
            ProjectScoped("04", "05", "07", "08", "09", "10", "11", "12", "13", "14", "15", "18", "19")),
    ];

    // 01, 15, 17 and 19 are once per project; the rest repeat for every building.
    private static List<SeedTemplateItem> Residential(bool liftsByDefault) =>
    [
        .. Enumerable.Range(1, 19).Select(n =>
        {
            var code = n.ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
            var scope = n is 1 or 15 or 17 or 19 ? TemplateItemScope.Project : TemplateItemScope.PerBuilding;
            return new SeedTemplateItem(code, scope, n != 16 || liftsByDefault);
        })
    ];

    private static List<SeedTemplateItem> ProjectScoped(params string[] tradeCodes) =>
        [.. tradeCodes.Select(code => new SeedTemplateItem(code, TemplateItemScope.Project))];
}
