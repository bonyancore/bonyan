namespace Construction.GoldenProject.Tests.Seed;

/// <summary>The fixed values every golden scenario refers to. Tests use these, never the GUIDs.</summary>
public static class GoldenData
{
    public const string TenantCode = "golden";
    public const string Currency = "EGP";
    public const string ProjectNameEn = "Golden Project";

    // Trade codes come from the Core seed catalogue; a work package takes its trade's code.
    public const string PlumbingTradeCode = "07";

    public const string PlumbingSubcontractCostCode = "07.S.010";

    public const decimal PlumbingBac = 1_200_000m;

    public const string CementNameEn = "Portland cement";
    public const string PipeNameEn = "PPR pipe";
    public const decimal CementTonnesPerBag = 0.05m;

    public static readonly string[] Roles =
    [
        "tenant_admin", "owner_executive", "project_manager", "cost_qs_engineer",
        "procurement_officer", "finance_controller", "superintendent", "foreman"
    ];

    public static string Email(string role) => $"{role}@golden.test";
}
