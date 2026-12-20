using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Planning.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlanningDbContext))]
[Migration("20261218120000_AddPlanningSettingsAndDailyReportLock")]
public sealed class AddPlanningSettingsAndDailyReportLock : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "planning_settings", schema: PlanningDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                time_zone = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, defaultValue: "Africa/Cairo"),
                daily_report_lock_hour = table.Column<int>(type: "integer", nullable: false, defaultValue: 10),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_planning_settings", x => x.id);
                table.CheckConstraint("ck_planning_settings_lock_hour", "daily_report_lock_hour BETWEEN 0 AND 23");
                table.CheckConstraint("ck_planning_settings_time_zone", "length(time_zone) BETWEEN 1 AND 100");
                table.ForeignKey("fk_planning_settings_core_projects", x => new { x.tenant_id, x.project_id },
                    principalSchema: "core", principalTable: "projects", principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("ux_planning_settings_tenant_project", "planning_settings",
            ["tenant_id", "project_id"], schema: PlanningDbContext.Schema, unique: true);
        migrationBuilder.EnableTenantRowLevelSecurity(PlanningDbContext.Schema, "planning_settings");

        migrationBuilder.Sql("""
            ALTER TABLE planning.daily_reports DROP CONSTRAINT IF EXISTS ck_daily_report_status;
            ALTER TABLE planning.daily_reports
                ADD CONSTRAINT ck_daily_report_status
                CHECK (status IN ('draft','submitted','reviewed','returned','locked'));
            ALTER TABLE planning.daily_reports ADD COLUMN locked_at TIMESTAMPTZ NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE planning.daily_reports DROP COLUMN IF EXISTS locked_at;
            ALTER TABLE planning.daily_reports DROP CONSTRAINT IF EXISTS ck_daily_report_status;
            ALTER TABLE planning.daily_reports
                ADD CONSTRAINT ck_daily_report_status
                CHECK (status IN ('draft','submitted','reviewed','returned'));
            """);
        migrationBuilder.DisableTenantRowLevelSecurity(PlanningDbContext.Schema, "planning_settings");
        migrationBuilder.DropTable("planning_settings", PlanningDbContext.Schema);
    }
}
