using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Platform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlatformDbContext))]
[Migration("20261205121000_AddPlanningDailyReportPermissions")]
public sealed class AddPlanningDailyReportPermissions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            INSERT INTO platform.permissions
                (id, code, module, resource, action, name_ar, name_en, description,
                 is_amount_limited, is_project_scoped, is_sensitive, min_plan, release, deprecated_at, created_at)
            VALUES
                (gen_random_uuid(), 'planning.daily_report.create', 'planning', 'daily_report', 'create', 'إنشاء تقرير يومي', 'Create Daily Report', 'Create and submit daily reports', false, true, false, 'starter', 'R1', NULL, now()),
                (gen_random_uuid(), 'planning.daily_report.view', 'planning', 'daily_report', 'view', 'عرض التقارير اليومية', 'View Daily Reports', 'View daily reports within accessible projects', false, true, false, 'starter', 'R1', NULL, now()),
                (gen_random_uuid(), 'planning.daily_report.review', 'planning', 'daily_report', 'review', 'مراجعة التقارير اليومية', 'Review Daily Reports', 'Review and return daily reports', false, true, false, 'starter', 'R1', NULL, now()),
                (gen_random_uuid(), 'planning.site_request.create', 'planning', 'site_request', 'create', 'إنشاء طلب موقع', 'Create Site Request', 'Create and submit site requests', false, true, false, 'starter', 'R1', NULL, now()),
                (gen_random_uuid(), 'planning.site_request.view', 'planning', 'site_request', 'view', 'عرض طلبات الموقع', 'View Site Requests', 'View site requests within accessible projects', false, true, false, 'starter', 'R1', NULL, now()),
                (gen_random_uuid(), 'planning.site_request.view_all', 'planning', 'site_request', 'view_all', 'عرض كل طلبات الموقع', 'View All Site Requests', 'View all site requests within accessible projects', false, true, false, 'starter', 'R1', NULL, now()),
                (gen_random_uuid(), 'planning.site_request.confirm', 'planning', 'site_request', 'confirm', 'تأكيد طلب الموقع', 'Confirm Site Request', 'Confirm and review site requests', false, true, false, 'starter', 'R1', NULL, now()),
                (gen_random_uuid(), 'planning.progress.create', 'planning', 'progress', 'create', 'تسجيل التقدم', 'Record Progress', 'Record progress entries', false, true, false, 'starter', 'R1', NULL, now()),
                (gen_random_uuid(), 'planning.progress.view', 'planning', 'progress', 'view', 'عرض التقدم', 'View Progress', 'View progress entries', false, true, false, 'starter', 'R1', NULL, now()),
                (gen_random_uuid(), 'planning.progress.verify', 'planning', 'progress', 'verify', 'التحقق من التقدم', 'Verify Progress', 'Verify and reject progress entries', false, true, false, 'starter', 'R1', NULL, now()),
                (gen_random_uuid(), 'planning.progress_config.manage', 'planning', 'progress_config', 'manage', 'إدارة إعدادات التقدم', 'Manage Progress Configuration', 'Configure work-package progress stages', false, true, false, 'starter', 'R1', NULL, now())
            ON CONFLICT (code) DO NOTHING;

            INSERT INTO platform.role_permissions (id, tenant_id, role_id, permission_id, field_scope, created_at)
            SELECT gen_random_uuid(), r.tenant_id, r.id, p.id, 'all', now()
            FROM (VALUES
                ('tenant_admin','planning.daily_report.create'), ('project_manager','planning.daily_report.create'),
                ('superintendent','planning.daily_report.create'), ('foreman','planning.daily_report.create'),
                ('tenant_admin','planning.daily_report.view'), ('owner_executive','planning.daily_report.view'),
                ('project_manager','planning.daily_report.view'), ('superintendent','planning.daily_report.view'),
                ('foreman','planning.daily_report.view'), ('cost_qs_engineer','planning.daily_report.view'),
                ('tenant_admin','planning.daily_report.review'), ('project_manager','planning.daily_report.review'),
                ('superintendent','planning.daily_report.review'),
                ('tenant_admin','planning.site_request.create'), ('project_manager','planning.site_request.create'),
                ('superintendent','planning.site_request.create'), ('foreman','planning.site_request.create'),
                ('tenant_admin','planning.site_request.view'), ('project_manager','planning.site_request.view'),
                ('superintendent','planning.site_request.view'), ('foreman','planning.site_request.view'),
                ('procurement_officer','planning.site_request.view'),
                ('tenant_admin','planning.site_request.view_all'), ('project_manager','planning.site_request.view_all'),
                ('superintendent','planning.site_request.view_all'), ('procurement_officer','planning.site_request.view_all'),
                ('tenant_admin','planning.site_request.confirm'), ('project_manager','planning.site_request.confirm'),
                ('superintendent','planning.site_request.confirm'),
                ('tenant_admin','planning.progress.create'), ('project_manager','planning.progress.create'),
                ('superintendent','planning.progress.create'), ('foreman','planning.progress.create'),
                ('tenant_admin','planning.progress.view'), ('owner_executive','planning.progress.view'),
                ('project_manager','planning.progress.view'), ('superintendent','planning.progress.view'),
                ('foreman','planning.progress.view'), ('cost_qs_engineer','planning.progress.view'), ('contracts_manager','planning.progress.view'),
                ('tenant_admin','planning.progress.verify'), ('project_manager','planning.progress.verify'), ('superintendent','planning.progress.verify'),
                ('tenant_admin','planning.progress_config.manage'), ('project_manager','planning.progress_config.manage'),
                ('superintendent','planning.progress_config.manage')
            ) AS grants(role_code, permission_code)
            JOIN platform.roles r ON r.code = grants.role_code AND r.kind = 'system'
            JOIN platform.permissions p ON p.code = grants.permission_code
            ON CONFLICT (tenant_id, role_id, permission_id) DO NOTHING;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DELETE FROM platform.role_permissions rp USING platform.permissions p
            WHERE rp.permission_id = p.id AND p.code IN ('planning.daily_report.create', 'planning.daily_report.view', 'planning.daily_report.review', 'planning.site_request.create', 'planning.site_request.view', 'planning.site_request.view_all', 'planning.site_request.confirm', 'planning.progress.create', 'planning.progress.view', 'planning.progress.verify', 'planning.progress_config.manage');
            DELETE FROM platform.permissions
            WHERE code IN ('planning.daily_report.create', 'planning.daily_report.view', 'planning.daily_report.review', 'planning.site_request.create', 'planning.site_request.view', 'planning.site_request.view_all', 'planning.site_request.confirm', 'planning.progress.create', 'planning.progress.view', 'planning.progress.verify', 'planning.progress_config.manage');
            """);
    }
}
