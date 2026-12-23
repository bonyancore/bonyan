using System.Reflection;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Platform.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Construction.Platform.Integration.Tests.Catalog;

/// <summary>
/// Guards against catalogue drift: a permission declared in <see cref="ModulePermissionCatalog"/>
/// but never inserted by any permission migration is invisible to the database. Endpoints guarded
/// by such a code answer 403 and every UI gate on it hides its control — which is exactly how the
/// trade dropdown in the work-packages form came back empty.
/// </summary>
public sealed class ModulePermissionCatalogCoverageTests
{
    /// <summary>
    /// Every migration that seeds <c>platform.permissions</c>, in the order they were written.
    /// A new permission migration must be added here as well as to the DbContext.
    /// </summary>
    private static readonly Type[] PermissionMigrations =
    [
        typeof(AddProcurementPermissions),
        typeof(AddCorePermissions),
        typeof(AddCoreZonePermissions),
        typeof(AddCostBudgetPermissions),
        typeof(SyncModulePermissionCatalog),
        typeof(AddTradeAndTemplateManagePermissions),
        typeof(AddTradeImportPermission),
        typeof(AddReportingPermissions),
        typeof(AddProcurementExecutionPermissions),
        typeof(AddPurchaseOrderPermissions),
        typeof(AddCashPermissions),
        typeof(AddCashPermissionsLegacySeed),
        typeof(AddProcurementDocumentPermissions),
        typeof(SyncProcurementCashDocsPermissions),
        typeof(AlignCashSpecPermissions),
        typeof(SeedBudgetViewAmountsPermission),
        typeof(AddContractsPermissions),
        typeof(AddContractsPaymentApplicationPermissions),
        typeof(AddContractsRetentionPermissions),
        typeof(AddContractsGuaranteePermissions),
        typeof(AddCoreE1Permissions)
    ];

    [Fact]
    public void EveryCataloguePermissionIsInsertedByAPermissionMigration()
    {
        var covered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var migrationType in PermissionMigrations)
        {
            covered.UnionWith(CodesDeclaredBy(migrationType));
        }

        var uncovered = ModulePermissionCatalog.All
            .Where(code => !covered.Contains(code))
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            uncovered.Length == 0,
            "These catalogue permissions are declared in ModulePermissionCatalog but no permission "
            + "migration inserts them, so they never reach platform.permissions: "
            + string.Join(", ", uncovered));
    }

    [Fact]
    public void PermissionMigrationListCoversEveryMigrationThatSeedsPermissions()
    {
        // A permission migration that is not listed above would let the coverage test pass while
        // the database still misses its codes. Catch that here rather than in production.
        var declared = PermissionMigrations.ToHashSet();
        var discovered = typeof(PlatformDbContext).Assembly
            .GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false }
                && typeof(Migration).IsAssignableFrom(type)
                && type.GetCustomAttribute<MigrationAttribute>() is not null)
            .Where(type => type.GetMethod("BuildPermissionSql",
                BindingFlags.NonPublic | BindingFlags.Static) is not null)
            .ToArray();

        var unlisted = discovered.Where(type => !declared.Contains(type)).Select(type => type.Name).ToArray();

        Assert.True(
            unlisted.Length == 0,
            "These migrations seed platform.permissions but are missing from PermissionMigrations: "
            + string.Join(", ", unlisted));
    }

    [Fact]
    public void ProcurementCashDocs_46Permissions_GrantZeroBusinessDataPermissionsToTenantAdmin_AndFollowSafeNotionScopes()
    {
        var synced46 = CodesDeclaredBy(typeof(SyncProcurementCashDocsPermissions))
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(46, synced46.Count);

        var applied = ModulePermissionCatalog.ApplyDefaultRoleGrants(MasterRoleTemplates.All, synced46);
        var byRole = applied.ToDictionary(
            r => r.Code,
            r => r.Grants.Select(g => g.PermissionCode).ToHashSet(StringComparer.Ordinal),
            StringComparer.Ordinal);

        // Spec 01 §2 + Specs 06/10/12 §10: tenant_admin has no business-data permissions by default.
        var tenantAdminLeaks = byRole["tenant_admin"].Intersect(synced46, StringComparer.Ordinal).ToArray();
        Assert.Empty(tenantAdminLeaks);

        // Cash unused permission has zero default role grants.
        Assert.DoesNotContain(applied, role => role.Grants.Any(g => g.PermissionCode == "cash.payable.create"));

        // Spec 12 §10 docs.document.create roles.
        foreach (var role in new[] { "document_controller", "qa_qc_engineer", "superintendent", "foreman", "project_manager", "procurement_officer" })
        {
            Assert.Contains("docs.document.create", byRole[role]);
        }

        // docs.document.update withheld from own-scoped roles until DocumentService enforces FieldScope.Own.
        Assert.Contains("docs.document.update", byRole["document_controller"]);
        Assert.Contains("docs.document.update", byRole["project_manager"]);
        foreach (var withheld in new[] { "qa_qc_engineer", "superintendent", "procurement_officer", "tenant_admin" })
        {
            Assert.DoesNotContain("docs.document.update", byRole[withheld]);
        }

        // Six unrestricted view grants withheld until owning modules enforce Notion role-specific trimming:
        Assert.DoesNotContain("procurement.purchase_order.view", byRole["foreman"]);
        Assert.DoesNotContain("procurement.purchase_order.view", byRole["superintendent"]);
        foreach (var kept in new[] { "owner_executive", "procurement_officer", "project_manager", "finance_controller", "cost_qs_engineer" })
        {
            Assert.Contains("procurement.purchase_order.view", byRole[kept]);
        }

        Assert.DoesNotContain("procurement.payment_batch.view", byRole["procurement_officer"]);
        foreach (var kept in new[] { "owner_executive", "finance_controller", "project_manager", "cost_qs_engineer" })
        {
            Assert.Contains("procurement.payment_batch.view", byRole[kept]);
        }

        Assert.DoesNotContain("cash.payable.view", byRole["procurement_officer"]);
        foreach (var kept in new[] { "owner_executive", "finance_controller", "project_manager" })
        {
            Assert.Contains("cash.payable.view", byRole[kept]);
        }

        Assert.DoesNotContain("docs.document.view", byRole["foreman"]);
        Assert.DoesNotContain("docs.document.view", byRole["procurement_officer"]);
        foreach (var kept in new[] { "owner_executive", "document_controller", "project_manager", "superintendent", "cost_qs_engineer", "contracts_manager", "qa_qc_engineer", "safety_officer" })
        {
            Assert.Contains("docs.document.view", byRole[kept]);
        }

        // Exact 46-code catalog-to-static-migration role/scope parity check.
        var expectedCatalogTuples = applied
            .SelectMany(r => r.Grants
                .Where(g => synced46.Contains(g.PermissionCode))
                .Select(g => (r.Code, g.PermissionCode, g.FieldScope.ToString().ToLowerInvariant())))
            .ToHashSet();

        var migrationTuples = RoleGrantsDeclaredBy(typeof(SyncProcurementCashDocsPermissions)).ToHashSet();

        Assert.Equal(expectedCatalogTuples, migrationTuples);
    }

    private static IEnumerable<(string RoleCode, string PermissionCode, string FieldScope)> RoleGrantsDeclaredBy(Type migrationType)
    {
        var builder = migrationType.GetMethod("BuildSystemRoleGrantsSql", BindingFlags.NonPublic | BindingFlags.Static);
        if (builder?.Invoke(null, null) is not string sql)
        {
            yield break;
        }

        foreach (var line in sql.Split('\n'))
        {
            var trimmed = line.Trim().TrimEnd(',');
            if (!trimmed.StartsWith("('", StringComparison.Ordinal) || !trimmed.EndsWith("')", StringComparison.Ordinal))
            {
                continue;
            }

            var parts = trimmed[1..^1].Split("', '");
            if (parts.Length == 3)
            {
                yield return (parts[0].TrimStart('\''), parts[1], parts[2].TrimEnd('\''));
            }
        }
    }

    /// <summary>
    /// Reads the codes a migration inserts by running its generated SQL and scraping the VALUES rows.
    /// </summary>
    private static IEnumerable<string> CodesDeclaredBy(Type migrationType)
    {
        var builder = migrationType.GetMethod("BuildPermissionSql", BindingFlags.NonPublic | BindingFlags.Static);
        if (builder?.Invoke(null, null) is not string sql)
        {
            yield break;
        }

        foreach (var line in sql.Split('\n'))
        {
            // Rows look like: (gen_random_uuid(), 'core.trade.view', 'core', ...
            var marker = line.IndexOf("gen_random_uuid(), '", StringComparison.Ordinal);
            if (marker < 0)
            {
                continue;
            }

            var start = marker + "gen_random_uuid(), '".Length;
            var end = line.IndexOf('\'', start);
            if (end > start)
            {
                yield return line[start..end];
            }
        }
    }
}
