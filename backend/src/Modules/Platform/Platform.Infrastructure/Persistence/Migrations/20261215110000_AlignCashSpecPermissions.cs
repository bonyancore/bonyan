using System.Text;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations;

/// <summary>
/// CSH-201: aligns the Cash catalogue with Spec 10 §10 permission names
/// (receivable.manage, payable.plan, payable.propose) and removes the earlier
/// legacy write codes (receivable.create/update, payable.create/update).
/// Idempotent and safe to run after <see cref="AddCashPermissions"/> and
/// <see cref="AddCashPermissionsLegacyCleanup"/>.
/// </summary>
[DbContext(typeof(PlatformDbContext))]
[Migration("20261215110000_AlignCashSpecPermissions")]
public partial class AlignCashSpecPermissions : Migration
{
    private static readonly IReadOnlySet<string> CashCodes = new HashSet<string>(
    [
        "cash.receivable.view",
        "cash.receivable.manage",
        "cash.payable.view",
        "cash.payable.plan",
        "cash.payable.propose",
        "cash.forecast.view"
    ], StringComparer.Ordinal);

    private static readonly string[] LegacyCashCodes =
    [
        "cash.receivable.create",
        "cash.receivable.update",
        "cash.payable.create",
        "cash.payable.update"
    ];

    private static readonly IReadOnlyList<PermissionCatalogSeed> CashCatalog = ModulePermissionCatalog.Catalog
        .Where(permission => CashCodes.Contains(permission.Code))
        .ToArray();

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var legacyCodes = string.Join(", ", LegacyCashCodes.Select(code => $"'{Sql(code)}'"));
        migrationBuilder.Sql($"""
            DELETE FROM platform.role_permissions rp
            USING platform.permissions p
            WHERE rp.permission_id = p.id AND p.code IN ({legacyCodes});

            DELETE FROM platform.permissions WHERE code IN ({legacyCodes});
            """);
        migrationBuilder.Sql(BuildPermissionSql());
        migrationBuilder.Sql(BuildSystemRoleGrantsSql());
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        var permissionCodes = string.Join(", ", CashCodes.Select(code => $"'{Sql(code)}'"));
        migrationBuilder.Sql($"""
            DELETE FROM platform.role_permissions rp
            USING platform.permissions p
            WHERE rp.permission_id = p.id AND p.code IN ({permissionCodes});

            DELETE FROM platform.permissions WHERE code IN ({permissionCodes});
            """);
    }

    private static string BuildPermissionSql()
    {
        var sb = new StringBuilder();
        sb.AppendLine("INSERT INTO platform.permissions (id, code, module, resource, action, name_ar, name_en, description, is_amount_limited, is_project_scoped, is_sensitive, min_plan, release, deprecated_at, created_at)");
        sb.AppendLine("VALUES");
        for (var index = 0; index < CashCatalog.Count; index++)
        {
            var permission = CashCatalog[index];
            var comma = index < CashCatalog.Count - 1 ? "," : string.Empty;
            sb.AppendLine(
                $"    (gen_random_uuid(), '{Sql(permission.Code)}', '{Sql(permission.Module)}', '{Sql(permission.Resource)}', '{Sql(permission.Action)}', '{Sql(permission.NameAr)}', '{Sql(permission.NameEn)}', '{Sql(permission.Description)}', {Bool(permission.IsAmountLimited)}, {Bool(permission.IsProjectScoped)}, {Bool(permission.IsSensitive)}, '{Sql(permission.MinPlan)}', '{Sql(permission.Release)}', NULL, now()){comma}");
        }

        sb.AppendLine("ON CONFLICT (code) DO UPDATE SET module = EXCLUDED.module, resource = EXCLUDED.resource, action = EXCLUDED.action, name_ar = EXCLUDED.name_ar, name_en = EXCLUDED.name_en, description = EXCLUDED.description, is_amount_limited = EXCLUDED.is_amount_limited, is_project_scoped = EXCLUDED.is_project_scoped, is_sensitive = EXCLUDED.is_sensitive, min_plan = EXCLUDED.min_plan, release = EXCLUDED.release;");
        return sb.ToString();
    }

    private static string BuildSystemRoleGrantsSql()
    {
        var moduleTemplates = ModulePermissionCatalog.ApplyDefaultRoleGrants(
            MasterRoleTemplates.All,
            CashCodes);
        var pairs = moduleTemplates
            .SelectMany(role => role.Grants
                .Where(grant => CashCodes.Contains(grant.PermissionCode))
                .Select(grant => (role.Code, grant.PermissionCode, grant.FieldScope)))
            .ToArray();

        if (pairs.Length == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        sb.AppendLine("INSERT INTO platform.role_permissions (id, tenant_id, role_id, permission_id, field_scope, created_at)");
        sb.AppendLine("SELECT gen_random_uuid(), r.tenant_id, r.id, p.id, v.field_scope, now()");
        sb.AppendLine("FROM (VALUES");
        for (var index = 0; index < pairs.Length; index++)
        {
            var (roleCode, permissionCode, fieldScope) = pairs[index];
            var comma = index < pairs.Length - 1 ? "," : string.Empty;
            sb.AppendLine(
                $"    ('{Sql(roleCode)}', '{Sql(permissionCode)}', '{Sql(fieldScope.ToDbValue())}'){comma}");
        }

        sb.AppendLine(") AS v(role_code, permission_code, field_scope)");
        sb.AppendLine("JOIN platform.roles r ON r.code = v.role_code AND r.kind = 'system'");
        sb.AppendLine("JOIN platform.permissions p ON p.code = v.permission_code");
        sb.AppendLine("ON CONFLICT (tenant_id, role_id, permission_id) DO NOTHING;");
        return sb.ToString();
    }

    private static string Sql(string value) => value.Replace("'", "''", StringComparison.Ordinal);
    private static string Bool(bool value) => value ? "true" : "false";
}
