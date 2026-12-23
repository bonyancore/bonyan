using System.Text;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Spec 02 §7.1 &amp; §10: seeds COR-E1 permissions (company settings, tax codes,
    /// fiscal calendar, exchange rates, holidays) and default system-role grants.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261217130000_AddCoreE1Permissions")]
    public partial class AddCoreE1Permissions : Migration
    {
        private sealed record PermissionRow(
            string Code,
            string Resource,
            string Action,
            string NameAr,
            string NameEn,
            string Description);

        private sealed record RoleGrantRow(string RoleCode, string PermissionCode);

        private static readonly PermissionRow[] Permissions =
        [
            new("core.company.view", "company", "view", "عرض إعدادات الشركة", "View Company Settings", "View company settings and enabled currencies"),
            new("core.company.manage", "company", "manage", "إدارة إعدادات الشركة", "Manage Company Settings", "Update company settings and currencies"),
            new("core.tax_code.view", "tax_code", "view", "عرض الأكواد الضريبية", "View Tax Codes", "View tax codes and effective rates"),
            new("core.tax_code.manage", "tax_code", "manage", "إدارة الأكواد الضريبية", "Manage Tax Codes", "Create and update tax codes and rates"),
            new("core.fiscal_calendar.view", "fiscal_calendar", "view", "عرض التقويم المالي", "View Fiscal Calendar", "View fiscal years and periods"),
            new("core.fiscal_calendar.manage", "fiscal_calendar", "manage", "إدارة التقويم المالي", "Manage Fiscal Calendar", "Create fiscal years and generate periods"),
            new("core.exchange_rate.view", "exchange_rate", "view", "عرض أسعار الصرف", "View Exchange Rates", "View and resolve currency exchange rates"),
            new("core.exchange_rate.manage", "exchange_rate", "manage", "إدارة أسعار الصرف", "Manage Exchange Rates", "Enter and import currency exchange rates"),
            new("core.calendar.view", "calendar", "view", "عرض الإجازات والتقويم", "View Holidays", "View company and project working-day calendars"),
            new("core.calendar.manage", "calendar", "manage", "إدارة الإجازات والتقويم", "Manage Holidays", "Manage company and project holidays"),
            new("core.cost_visibility.view", "cost_visibility", "view", "عرض التكاليف والأسعار", "View Project Cost Visibility", "View sensitive contract values, reference rates, and cost figures")
        ];

        private static readonly RoleGrantRow[] SystemRoleGrants =
        [
            new("owner_executive", "core.company.view"),
            new("project_manager", "core.company.view"),
            new("finance_controller", "core.company.view"),
            new("cost_qs_engineer", "core.company.view"),
            new("contracts_manager", "core.company.view"),

            new("owner_executive", "core.tax_code.view"),
            new("project_manager", "core.tax_code.view"),
            new("finance_controller", "core.tax_code.view"),
            new("cost_qs_engineer", "core.tax_code.view"),
            new("contracts_manager", "core.tax_code.view"),
            new("procurement_officer", "core.tax_code.view"),
            new("finance_controller", "core.tax_code.manage"),

            new("owner_executive", "core.fiscal_calendar.view"),
            new("project_manager", "core.fiscal_calendar.view"),
            new("finance_controller", "core.fiscal_calendar.view"),
            new("cost_qs_engineer", "core.fiscal_calendar.view"),
            new("finance_controller", "core.fiscal_calendar.manage"),

            new("owner_executive", "core.exchange_rate.view"),
            new("project_manager", "core.exchange_rate.view"),
            new("finance_controller", "core.exchange_rate.view"),
            new("cost_qs_engineer", "core.exchange_rate.view"),
            new("contracts_manager", "core.exchange_rate.view"),
            new("procurement_officer", "core.exchange_rate.view"),
            new("finance_controller", "core.exchange_rate.manage"),

            new("owner_executive", "core.calendar.view"),
            new("project_manager", "core.calendar.view"),
            new("superintendent", "core.calendar.view"),
            new("foreman", "core.calendar.view"),
            new("cost_qs_engineer", "core.calendar.view"),
            new("project_manager", "core.calendar.manage"),
            new("owner_executive", "core.cost_visibility.view"),
            new("project_manager", "core.cost_visibility.view"),
            new("finance_controller", "core.cost_visibility.view"),
            new("cost_qs_engineer", "core.cost_visibility.view"),
            new("contracts_manager", "core.cost_visibility.view")
        ];

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            var sb = new StringBuilder();
            sb.AppendLine("INSERT INTO platform.permissions (id, code, module, resource, action, name_ar, name_en, description, is_amount_limited, is_project_scoped, is_sensitive, min_plan, release, deprecated_at, created_at)");
            sb.AppendLine("VALUES");
            for (var i = 0; i < Permissions.Length; i++)
            {
                var p = Permissions[i];
                var comma = i < Permissions.Length - 1 ? "," : string.Empty;
                sb.AppendLine(
                    $"    (gen_random_uuid(), '{Sql(p.Code)}', 'core', '{Sql(p.Resource)}', '{Sql(p.Action)}', '{Sql(p.NameAr)}', '{Sql(p.NameEn)}', '{Sql(p.Description)}', false, false, false, 'starter', 'R1', NULL, now()){comma}");
            }
            sb.AppendLine("ON CONFLICT (code) DO UPDATE SET module = EXCLUDED.module, resource = EXCLUDED.resource, action = EXCLUDED.action, name_ar = EXCLUDED.name_ar, name_en = EXCLUDED.name_en, description = EXCLUDED.description;");
            migrationBuilder.Sql(sb.ToString());

            var grants = new StringBuilder();
            grants.AppendLine("INSERT INTO platform.role_permissions (id, tenant_id, role_id, permission_id, field_scope, created_at)");
            grants.AppendLine("SELECT gen_random_uuid(), r.tenant_id, r.id, p.id, 'all', now()");
            grants.AppendLine("FROM (VALUES");
            for (var i = 0; i < SystemRoleGrants.Length; i++)
            {
                var g = SystemRoleGrants[i];
                var comma = i < SystemRoleGrants.Length - 1 ? "," : string.Empty;
                grants.AppendLine($"    ('{Sql(g.RoleCode)}', '{Sql(g.PermissionCode)}'){comma}");
            }
            grants.AppendLine(") AS v(role_code, permission_code)");
            grants.AppendLine("JOIN platform.roles r ON r.code = v.role_code AND r.kind = 'system'");
            grants.AppendLine("JOIN platform.permissions p ON p.code = v.permission_code");
            grants.AppendLine("ON CONFLICT (tenant_id, role_id, permission_id) DO NOTHING;");
            migrationBuilder.Sql(grants.ToString());
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            var codes = string.Join(", ", Permissions.Select(p => $"'{Sql(p.Code)}'"));
            migrationBuilder.Sql($"""
                DELETE FROM platform.role_permissions rp
                USING platform.permissions p
                WHERE rp.permission_id = p.id AND p.code IN ({codes});

                DELETE FROM platform.permissions WHERE code IN ({codes});
                """);
        }

        private static string Sql(string value) => value.Replace("'", "''", StringComparison.Ordinal);
    }
}
