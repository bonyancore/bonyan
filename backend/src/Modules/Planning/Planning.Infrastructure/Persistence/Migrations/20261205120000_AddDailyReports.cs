using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Planning.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlanningDbContext))]
[Migration("20261205120000_AddDailyReports")]
public sealed class AddDailyReports : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "daily_reports", schema: PlanningDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                report_no = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                report_date = table.Column<DateOnly>(type: "date", nullable: false),
                author_id = table.Column<Guid>(type: "uuid", nullable: false),
                weather = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                manpower_total = table.Column<int>(type: "integer", nullable: false),
                work_stopped = table.Column<bool>(type: "boolean", nullable: false),
                summary_note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                review_note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                reviewed_by = table.Column<Guid>(type: "uuid", nullable: true),
                is_late = table.Column<bool>(type: "boolean", nullable: false),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_daily_reports", x => x.id);
                table.CheckConstraint("ck_daily_report_manpower", "manpower_total >= 0");
                table.CheckConstraint("ck_daily_report_status", "status IN ('draft','submitted','reviewed','returned')");
                table.ForeignKey("fk_daily_reports_core_projects", x => new { x.tenant_id, x.project_id },
                    principalSchema: "core", principalTable: "projects", principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("ux_daily_report_tenant_project_date", "daily_reports",
            ["tenant_id", "project_id", "report_date"], schema: PlanningDbContext.Schema, unique: true);
        migrationBuilder.CreateIndex("ux_daily_report_tenant_number", "daily_reports",
            ["tenant_id", "report_no"], schema: PlanningDbContext.Schema, unique: true);
        migrationBuilder.EnableTenantRowLevelSecurity(PlanningDbContext.Schema, "daily_reports");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableTenantRowLevelSecurity(PlanningDbContext.Schema, "daily_reports");
        migrationBuilder.DropTable("daily_reports", PlanningDbContext.Schema);
    }
}
