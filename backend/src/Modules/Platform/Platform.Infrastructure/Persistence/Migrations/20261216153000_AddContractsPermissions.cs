using System.Text;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlatformDbContext))]
[Migration("20261216153000_AddContractsPermissions")]
public partial class AddContractsPermissions : Migration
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
        new("contracts.contract.view", "contracts", "contract", "view", "عرض عقود العملاء", "View Client Contracts", "View client contracts and versions", IsProjectScoped: true),
        new("contracts.contract.create", "contracts", "contract", "create", "إنشاء عقد عميل", "Create Client Contract", "Create draft client contracts", IsProjectScoped: true),
        new("contracts.contract.update", "contracts", "contract", "update", "تعديل عقد عميل", "Update Client Contract", "Edit draft client contracts and lifecycle transitions", IsProjectScoped: true),
        new("contracts.contract.sign", "contracts", "contract", "sign", "توقيع عقد عميل", "Sign Client Contract", "Sign draft client contracts", IsProjectScoped: true, IsSensitive: true),
        new("contracts.contract.amend", "contracts", "contract", "amend", "تعديل شروط العقد", "Amend Client Contract", "Create contract amendment versions", IsProjectScoped: true),
        new("contracts.contract.terminate", "contracts", "contract", "terminate", "إنهاء عقد عميل", "Terminate Client Contract", "Terminate active client contracts", IsProjectScoped: true, IsSensitive: true),
        new("contracts.boq.view", "contracts", "boq", "view", "عرض مقايسة العقد", "View Contract BOQ", "View contract BOQ items and hierarchy", IsProjectScoped: true),
        new("contracts.boq.manage", "contracts", "boq", "manage", "إدارة مقايسة العقد", "Manage Contract BOQ", "Create, update, and delete BOQ items on draft contracts", IsProjectScoped: true),
        new("contracts.boq.import", "contracts", "boq", "import", "استيراد مقايسة العقد", "Import Contract BOQ", "Import BOQ items from Excel or CSV", IsProjectScoped: true),
        new("contracts.amounts.view", "contracts", "amounts", "view", "عرض المبالغ التعاقدية", "View Contract Amounts", "View monetary contract values, unit rates, and amounts", IsAmountLimited: true, IsProjectScoped: true)
    ];

    private static readonly RoleGrantRow[] SystemRoleGrants =
    [
        new("owner_executive", "contracts.contract.view"),
        new("contracts_manager", "contracts.contract.view"),
        new("project_manager", "contracts.contract.view"),
        new("finance_controller", "contracts.contract.view"),
        new("cost_qs_engineer", "contracts.contract.view"),
        new("document_controller", "contracts.contract.view"),
        new("superintendent", "contracts.contract.view"),
        new("contracts_manager", "contracts.contract.create"),
        new("contracts_manager", "contracts.contract.update"),
        new("owner_executive", "contracts.contract.sign"),
        new("contracts_manager", "contracts.contract.sign"),
        new("contracts_manager", "contracts.contract.amend"),
        new("owner_executive", "contracts.contract.terminate"),
        new("contracts_manager", "contracts.contract.terminate"),
        new("owner_executive", "contracts.boq.view"),
        new("contracts_manager", "contracts.boq.view"),
        new("project_manager", "contracts.boq.view"),
        new("finance_controller", "contracts.boq.view"),
        new("cost_qs_engineer", "contracts.boq.view"),
        new("superintendent", "contracts.boq.view"),
        new("contracts_manager", "contracts.boq.manage"),
        new("cost_qs_engineer", "contracts.boq.manage"),
        new("contracts_manager", "contracts.boq.import"),
        new("cost_qs_engineer", "contracts.boq.import"),
        new("owner_executive", "contracts.amounts.view"),
        new("contracts_manager", "contracts.amounts.view"),
        new("project_manager", "contracts.amounts.view"),
        new("finance_controller", "contracts.amounts.view"),
        new("cost_qs_engineer", "contracts.amounts.view")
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
