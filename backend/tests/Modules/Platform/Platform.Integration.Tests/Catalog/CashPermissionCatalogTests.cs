using System.Reflection;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence.Migrations;
using Xunit;

namespace Construction.Platform.Integration.Tests.Catalog;

/// <summary>
/// CSH-201: verifies the Cash permission catalogue and Spec 10 §2 role matrix.
/// </summary>
public sealed class CashPermissionCatalogTests
{
    private static readonly string[] CashCodes =
    [
        "cash.receivable.view", "cash.receivable.create", "cash.receivable.update",
        "cash.payable.view", "cash.payable.create", "cash.payable.update",
        "cash.forecast.view"
    ];

    [Fact]
    public void AllSevenCashPermissions_AreInCatalog_AndProjectScoped()
    {
        foreach (var code in CashCodes)
        {
            var permission = ModulePermissionCatalog.Catalog.Single(p => p.Code == code);
            Assert.True(permission.IsProjectScoped, $"{code} must be project-scoped.");
        }
    }

    [Fact]
    public void RoleMatrix_Matches_Spec10Section2()
    {
        var grants = ModulePermissionCatalog.ApplyDefaultRoleGrants(
            MasterRoleTemplates.All,
            new HashSet<string>(CashCodes, StringComparer.Ordinal));

        Dictionary<string, string[]> ByRole() => grants.ToDictionary(
            r => r.Code,
            r => r.Grants.Where(g => CashCodes.Contains(g.PermissionCode))
                .Select(g => g.PermissionCode).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
            StringComparer.Ordinal);

        var map = ByRole();

        Assert.Empty(map["cost_qs_engineer"]);
        Assert.Empty(map["tenant_admin"]);
        Assert.Equal(
            [
                "cash.forecast.view", "cash.payable.create", "cash.payable.update", "cash.payable.view",
                "cash.receivable.create", "cash.receivable.update", "cash.receivable.view"
            ],
            map["finance_controller"]);
        Assert.Equal(
            ["cash.forecast.view", "cash.payable.view", "cash.receivable.view"],
            map["owner_executive"]);
        Assert.Equal(
            ["cash.forecast.view", "cash.payable.view", "cash.receivable.view"],
            map["project_manager"]);
        Assert.Equal(
            ["cash.forecast.view", "cash.receivable.view"],
            map["contracts_manager"]);
        Assert.Equal(
            ["cash.payable.update", "cash.payable.view"],
            map["procurement_officer"]);
        foreach (var role in new[] { "foreman", "superintendent", "document_controller", "qa_qc_engineer", "safety_officer", "estimator" })
        {
            Assert.Empty(map[role]);
        }
    }

    [Fact]
    public void MigrationSql_Contains_ProjectScoped_Flag_And_Expected_Grants()
    {
        var permissionSql = (string)typeof(AddCashPermissions)
            .GetMethod("BuildPermissionSql", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, null)!;
        var grantSql = (string)typeof(AddCashPermissions)
            .GetMethod("BuildSystemRoleGrantsSql", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, null)!;

        foreach (var code in CashCodes)
        {
            Assert.Contains(code, permissionSql);
            Assert.Contains(code, grantSql);
            Assert.Contains(", true,", permissionSql); // is_project_scoped rendered as boolean true
        }

        Assert.Contains("finance_controller", grantSql);
        Assert.Contains("procurement_officer", grantSql);
        Assert.Contains("contracts_manager", grantSql);
        Assert.DoesNotContain("tenant_admin", grantSql);
        Assert.DoesNotContain("cost_qs_engineer", grantSql);
        Assert.DoesNotContain("foreman", grantSql);
    }
}
