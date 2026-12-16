using System.Reflection;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence.Migrations;
using Xunit;

namespace Construction.Platform.Integration.Tests.Catalog;

/// <summary>
/// CSH-201: verifies the Cash permission catalogue. The Cash codes from main stay with their
/// main role grants, and the three Spec 10 §10 codes sit next to them.
/// </summary>
public sealed class CashPermissionCatalogTests
{
    private static readonly string[] SpecCodes =
    [
        "cash.receivable.view", "cash.receivable.manage",
        "cash.payable.view", "cash.payable.plan", "cash.payable.propose",
        "cash.forecast.view"
    ];

    private static readonly string[] LegacyCodes =
    [
        "cash.receivable.create", "cash.receivable.update",
        "cash.payable.create", "cash.payable.update"
    ];

    private static readonly string[] AllCashCodes = [.. SpecCodes, .. LegacyCodes];

    [Fact]
    public void SpecCashPermissions_AreInCatalog_AndProjectScoped()
    {
        foreach (var code in SpecCodes)
        {
            var permission = ModulePermissionCatalog.Catalog.Single(p => p.Code == code);
            Assert.True(permission.IsProjectScoped, $"{code} must be project-scoped.");
        }
    }

    [Fact]
    public void MainCashPermissions_AreStillInCatalog()
    {
        foreach (var code in LegacyCodes)
        {
            var matches = ModulePermissionCatalog.Catalog.Where(p => p.Code == code).ToArray();
            Assert.True(matches.Length == 1, $"{code} must stay in the catalogue exactly once.");
            Assert.Equal("cash", matches[0].Module);
        }
    }

    [Fact]
    public void RoleMatrix_KeepsMainGrants_AndAddsSpec10Grants()
    {
        var grants = ModulePermissionCatalog.ApplyDefaultRoleGrants(
            MasterRoleTemplates.All,
            new HashSet<string>(AllCashCodes, StringComparer.Ordinal));

        Dictionary<string, string[]> ByRole() => grants.ToDictionary(
            r => r.Code,
            r => r.Grants.Where(g => AllCashCodes.Contains(g.PermissionCode))
                .Select(g => g.PermissionCode).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
            StringComparer.Ordinal);

        var map = ByRole();

        // Main rule (Spec 01 §2): tenant_admin has no Cash business-data grant.
        Assert.Empty(map["tenant_admin"]);
        Assert.Empty(map["cost_qs_engineer"]);

        // finance_controller keeps every main Cash grant and gains the three new Spec 10 codes.
        Assert.Equal(
            [
                "cash.forecast.view", "cash.payable.plan", "cash.payable.propose", "cash.payable.update",
                "cash.payable.view", "cash.receivable.create", "cash.receivable.manage",
                "cash.receivable.update", "cash.receivable.view"
            ],
            map["finance_controller"]);

        // Main withholds cash.payable.create from every role on purpose.
        Assert.DoesNotContain("cash.payable.create", map.Values.SelectMany(x => x));

        Assert.Equal(
            ["cash.forecast.view", "cash.payable.view", "cash.receivable.view"],
            map["owner_executive"]);
        Assert.Equal(
            ["cash.forecast.view", "cash.payable.view", "cash.receivable.view"],
            map["project_manager"]);
        Assert.Equal(
            ["cash.forecast.view", "cash.receivable.view"],
            map["contracts_manager"]);

        // Main withholds cash.payable.view from procurement_officer; the new propose code is granted.
        Assert.Equal(["cash.payable.propose"], map["procurement_officer"]);

        foreach (var role in new[] { "foreman", "superintendent", "document_controller", "qa_qc_engineer", "safety_officer", "estimator" })
        {
            Assert.Empty(map[role]);
        }
    }

    [Fact]
    public void AlignMigration_SeedsSpecCodes_AndDeletesNothing()
    {
        var permissionSql = (string)typeof(AlignCashSpecPermissions)
            .GetMethod("BuildPermissionSql", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, null)!;
        var grantSql = (string)typeof(AlignCashSpecPermissions)
            .GetMethod("BuildSystemRoleGrantsSql", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, null)!;

        foreach (var code in SpecCodes)
        {
            Assert.Contains(code, permissionSql);
            Assert.Contains(code, grantSql);
        }

        Assert.Contains(", true,", permissionSql); // is_project_scoped rendered as boolean true
        Assert.Contains("finance_controller", grantSql);
        Assert.Contains("procurement_officer", grantSql);
        Assert.Contains("contracts_manager", grantSql);
        Assert.DoesNotContain("cost_qs_engineer", grantSql);
        Assert.DoesNotContain("foreman", grantSql);
        Assert.DoesNotContain("tenant_admin", grantSql);

        // The align migration must not mention the legacy codes, so it cannot drop them.
        foreach (var code in LegacyCodes)
        {
            Assert.DoesNotContain(code, permissionSql);
        }
    }

    [Fact]
    public void LegacySeedMigration_StillSeedsTheMainCashCodes()
    {
        var permissionSql = (string)typeof(AddCashPermissionsLegacySeed)
            .GetMethod("BuildPermissionSql", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, null)!;
        var grantSql = (string)typeof(AddCashPermissionsLegacySeed)
            .GetMethod("BuildSystemRoleGrantsSql", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, null)!;

        foreach (var code in LegacyCodes)
        {
            Assert.Contains(code, permissionSql);
        }

        // Main gives cash.payable.create no default role, so it has no grant row.
        foreach (var code in LegacyCodes.Where(code => code != "cash.payable.create"))
        {
            Assert.Contains(code, grantSql);
        }

        Assert.DoesNotContain("cash.payable.create", grantSql);
        Assert.Contains("finance_controller", grantSql);
    }
}
