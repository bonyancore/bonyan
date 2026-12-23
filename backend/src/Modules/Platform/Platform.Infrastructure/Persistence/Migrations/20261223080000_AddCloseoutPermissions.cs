using System.Text;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlatformDbContext))]
[Migration("20261223080000_AddCloseoutPermissions")]
public partial class AddCloseoutPermissions : Migration
{
    private sealed record PermissionRow(
        string Code,
        string Module,
        string Resource,
        string Action,
        string NameAr,
        string NameEn,
        string Description,
        bool IsAmountLimited = false,
        bool IsProjectScoped = false,
        bool IsSensitive = false,
        string MinPlan = "starter",
        string Release = "R1");

    private sealed record RoleGrantRow(
        string RoleCode,
        string PermissionCode,
        string FieldScope = "all");

    private static readonly PermissionRow[] Permissions =
    [
        new("closeout.punch_item.view", "closeout", "punch_item", "view", "عرض ملاحظات التسليم", "View Punch Items", "View closeout punch items and their status", IsProjectScoped: true),
        new("closeout.punch_item.manage", "closeout", "punch_item", "manage", "إدارة ملاحظات التسليم", "Manage Punch Items", "Raise and close closeout punch items", IsProjectScoped: true)
    ];

    private static readonly RoleGrantRow[] SystemRoleGrants =
    [
        new("tenant_admin", "closeout.punch_item.view"),
        new("owner_executive", "closeout.punch_item.view"),
        new("project_manager", "closeout.punch_item.view"),
        new("superintendent", "closeout.punch_item.view"),
        new("contracts_manager", "closeout.punch_item.view"),
        new("tenant_admin", "closeout.punch_item.manage"),
        new("project_manager", "closeout.punch_item.manage"),
        new("superintendent", "closeout.punch_item.manage")
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            INSERT INTO platform.module_catalog (code, section_code, name_ar, name_en, kind, depends_on, features, release, is_sellable)
            VALUES ('closeout', 'learning', 'الإغلاق والتسليم', 'Closeout', 'module', ARRAY['core']::text[], '{}'::text[], 'R1', true)
            ON CONFLICT (code) DO UPDATE SET section_code = EXCLUDED.section_code, name_ar = EXCLUDED.name_ar, name_en = EXCLUDED.name_en, depends_on = EXCLUDED.depends_on, release = EXCLUDED.release, is_sellable = EXCLUDED.is_sellable;

            INSERT INTO platform.plan_module_defaults (plan_code, module_code, included, limits)
            VALUES
                ('starter', 'closeout', true, '{}'::jsonb),
                ('growth', 'closeout', true, '{}'::jsonb),
                ('enterprise', 'closeout', true, '{}'::jsonb)
            ON CONFLICT (plan_code, module_code) DO UPDATE SET included = EXCLUDED.included, limits = EXCLUDED.limits;
            """);
        migrationBuilder.Sql(BuildPermissionSql());
        migrationBuilder.Sql(BuildSystemRoleGrantsSql());
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        var permissionCodes = string.Join(", ", Permissions.Select(p => $"'{Sql(p.Code)}'"));
        migrationBuilder.Sql($"""
            DELETE FROM platform.role_permissions rp
            USING platform.permissions p
            WHERE rp.permission_id = p.id AND p.code IN ({permissionCodes});

            DELETE FROM platform.permissions WHERE code IN ({permissionCodes});

            DELETE FROM platform.plan_module_defaults WHERE module_code = 'closeout';
            DELETE FROM platform.module_catalog WHERE code = 'closeout';
            """);
    }

    private static string BuildPermissionSql()
    {
        var sb = new StringBuilder();
        sb.AppendLine("INSERT INTO platform.permissions (id, code, module, resource, action, name_ar, name_en, description, is_amount_limited, is_project_scoped, is_sensitive, min_plan, release, deprecated_at, created_at)");
        sb.AppendLine("VALUES");
        for (var index = 0; index < Permissions.Length; index++)
        {
            var permission = Permissions[index];
            var comma = index < Permissions.Length - 1 ? "," : string.Empty;
            sb.AppendLine(
                $"    (gen_random_uuid(), '{Sql(permission.Code)}', '{Sql(permission.Module)}', '{Sql(permission.Resource)}', '{Sql(permission.Action)}', '{Sql(permission.NameAr)}', '{Sql(permission.NameEn)}', '{Sql(permission.Description)}', {Bool(permission.IsAmountLimited)}, {Bool(permission.IsProjectScoped)}, {Bool(permission.IsSensitive)}, '{Sql(permission.MinPlan)}', '{Sql(permission.Release)}', NULL, now()){comma}");
        }

        sb.AppendLine("ON CONFLICT (code) DO UPDATE SET module = EXCLUDED.module, resource = EXCLUDED.resource, action = EXCLUDED.action, name_ar = EXCLUDED.name_ar, name_en = EXCLUDED.name_en, description = EXCLUDED.description, is_amount_limited = EXCLUDED.is_amount_limited, is_project_scoped = EXCLUDED.is_project_scoped, is_sensitive = EXCLUDED.is_sensitive, min_plan = EXCLUDED.min_plan, release = EXCLUDED.release;");
        return sb.ToString();
    }

    private static string BuildSystemRoleGrantsSql()
    {
        var sb = new StringBuilder();
        sb.AppendLine("INSERT INTO platform.role_permissions (id, tenant_id, role_id, permission_id, field_scope, created_at)");
        sb.AppendLine("SELECT gen_random_uuid(), r.tenant_id, r.id, p.id, v.field_scope, now()");
        sb.AppendLine("FROM (VALUES");
        for (var index = 0; index < SystemRoleGrants.Length; index++)
        {
            var grant = SystemRoleGrants[index];
            var comma = index < SystemRoleGrants.Length - 1 ? "," : string.Empty;
            sb.AppendLine(
                $"    ('{Sql(grant.RoleCode)}', '{Sql(grant.PermissionCode)}', '{Sql(grant.FieldScope)}'){comma}");
        }

        sb.AppendLine(") AS v(role_code, permission_code, field_scope)");
        sb.AppendLine("JOIN platform.roles r ON r.code = v.role_code AND r.kind = 'system'");
        sb.AppendLine("JOIN platform.permissions p ON p.code = v.permission_code");
        sb.AppendLine("ON CONFLICT (tenant_id, role_id, permission_id) DO UPDATE SET field_scope = EXCLUDED.field_scope;");
        return sb.ToString();
    }

    private static string Sql(string value) => value.Replace("'", "''", StringComparison.Ordinal);
    private static string Bool(bool value) => value ? "true" : "false";
}
