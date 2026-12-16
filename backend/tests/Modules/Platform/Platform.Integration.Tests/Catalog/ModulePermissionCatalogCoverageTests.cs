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
        typeof(AddPurchaseOrderPermissions),
        typeof(AddProcurementDocumentPermissions),
        typeof(SeedBudgetViewAmountsPermission),
        typeof(AddCashPermissions),
        typeof(AddCashPermissionsLegacyCleanup),
        typeof(AlignCashSpecPermissions)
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
