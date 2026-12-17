using System.Text;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlatformDbContext))]
[Migration("20261217060000_AddContractsRetentionPermissions")]
public partial class AddContractsRetentionPermissions : Migration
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
        new("contracts.retention.view", "contracts", "retention", "view", "عرض جدول المحتجزات", "View Retention Schedule", "View contract retention balances, release rules, and gate status", IsProjectScoped: true),
        new("contracts.retention.request_release", "contracts", "retention", "request_release", "طلب إفراج عن محتجز", "Request Retention Release", "Request a staged retention release when closeout gates are satisfied", IsProjectScoped: true),
        new("contracts.retention.approve_release", "contracts", "retention", "approve_release", "اعتماد إفراج عن محتجز", "Approve Retention Release", "Approve, reject, or cancel a retention release request", IsAmountLimited: true, IsProjectScoped: true, IsSensitive: true)
    ];

    private static readonly RoleGrantRow[] SystemRoleGrants =
    [
        new("contracts_manager", "contracts.retention.view"),
        new("finance_controller", "contracts.retention.view"),
        new("project_manager", "contracts.retention.view"),
        new("owner_executive", "contracts.retention.view"),
        new("contracts_manager", "contracts.retention.request_release"),
        new("finance_controller", "contracts.retention.approve_release"),
        new("contracts_manager", "contracts.retention.approve_release"),
        new("owner_executive", "contracts.retention.approve_release")
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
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
