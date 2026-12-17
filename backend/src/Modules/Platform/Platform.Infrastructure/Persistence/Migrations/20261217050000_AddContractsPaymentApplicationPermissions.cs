using System.Text;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlatformDbContext))]
[Migration("20261217050000_AddContractsPaymentApplicationPermissions")]
public partial class AddContractsPaymentApplicationPermissions : Migration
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
        new("contracts.measurement.view", "contracts", "measurement", "view", "عرض حصر الأعمال", "View Measurement Sheets", "View measurement sheets and quantities", IsProjectScoped: true),
        new("contracts.measurement.edit", "contracts", "measurement", "edit", "تعديل حصر الأعمال", "Edit Measurement Sheets", "Create and edit measurement sheet quantities", IsProjectScoped: true),
        new("contracts.measurement.verify", "contracts", "measurement", "verify", "اعتماد حصر الأعمال", "Verify Measurement Sheets", "Verify executed measurement quantities", IsProjectScoped: true),
        new("contracts.measurement.correct", "contracts", "measurement", "correct", "تصحيح حصر الأعمال", "Correct Measurement Quantities", "Record negative measurement corrections with reason", IsProjectScoped: true, IsSensitive: true),
        new("contracts.payment_application.view", "contracts", "payment_application", "view", "عرض المستخلصات", "View Payment Applications", "View payment applications and certificates", IsProjectScoped: true),
        new("contracts.payment_application.create", "contracts", "payment_application", "create", "إنشاء مستخلص", "Create Payment Application", "Create payment application drafts and revisions", IsProjectScoped: true),
        new("contracts.payment_application.update", "contracts", "payment_application", "update", "تعديل مستخلص", "Update Payment Application", "Edit draft payment applications and submit for review", IsProjectScoped: true),
        new("contracts.payment_application.review", "contracts", "payment_application", "review", "مراجعة مستخلص", "Review Payment Application", "Approve or reject payment application reviews", IsAmountLimited: true, IsProjectScoped: true, IsSensitive: true),
        new("contracts.payment_application.submit", "contracts", "payment_application", "submit", "تقديم مستخلص", "Submit Payment Application", "Submit reviewed payment applications to client", IsProjectScoped: true),
        new("contracts.payment_application.record_certification", "contracts", "payment_application", "record_certification", "تسجيل اعتماد العميل", "Record Client Certification", "Record client certificate figures and differences", IsProjectScoped: true),
        new("contracts.payment_application.skip_sequence", "contracts", "payment_application", "skip_sequence", "تجاوز تسلسل المستخلصات", "Skip Payment Application Sequence", "Override sequential period lock on payment applications", IsProjectScoped: true, IsSensitive: true)
    ];

    private static readonly RoleGrantRow[] SystemRoleGrants =
    [
        new("cost_qs_engineer", "contracts.measurement.view"),
        new("contracts_manager", "contracts.measurement.view"),
        new("project_manager", "contracts.measurement.view"),
        new("superintendent", "contracts.measurement.view"),
        new("cost_qs_engineer", "contracts.measurement.edit"),
        new("superintendent", "contracts.measurement.verify"),
        new("cost_qs_engineer", "contracts.measurement.verify"),
        new("cost_qs_engineer", "contracts.measurement.correct"),
        new("project_manager", "contracts.measurement.correct"),
        new("cost_qs_engineer", "contracts.payment_application.view"),
        new("contracts_manager", "contracts.payment_application.view"),
        new("project_manager", "contracts.payment_application.view"),
        new("finance_controller", "contracts.payment_application.view"),
        new("owner_executive", "contracts.payment_application.view"),
        new("document_controller", "contracts.payment_application.view"),
        new("superintendent", "contracts.payment_application.view"),
        new("cost_qs_engineer", "contracts.payment_application.create"),
        new("contracts_manager", "contracts.payment_application.create"),
        new("cost_qs_engineer", "contracts.payment_application.update"),
        new("contracts_manager", "contracts.payment_application.update"),
        new("project_manager", "contracts.payment_application.review"),
        new("owner_executive", "contracts.payment_application.review"),
        new("contracts_manager", "contracts.payment_application.submit"),
        new("cost_qs_engineer", "contracts.payment_application.submit"),
        new("contracts_manager", "contracts.payment_application.record_certification"),
        new("cost_qs_engineer", "contracts.payment_application.record_certification"),
        new("project_manager", "contracts.payment_application.skip_sequence")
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
