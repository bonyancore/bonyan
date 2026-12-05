using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Planning.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlanningDbContext))]
[Migration("20261205130000_AddProgressEntries")]
public sealed class AddProgressEntries : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex("ux_activities_tenant_id_project", "activities",
            ["tenant_id", "id", "project_id"], schema: PlanningDbContext.Schema, unique: true);
        migrationBuilder.CreateTable("progress_entries", schema: PlanningDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                entry_no = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                work_package_id = table.Column<Guid>(type: "uuid", nullable: false),
                activity_id = table.Column<Guid>(type: "uuid", nullable: false),
                zone_id = table.Column<Guid>(type: "uuid", nullable: true),
                entry_date = table.Column<DateOnly>(type: "date", nullable: false),
                method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                quantity_done = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                cumulative_quantity = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                reported_pct = table.Column<decimal>(type: "numeric(7,4)", nullable: false),
                verified_qty = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                verified_pct = table.Column<decimal>(type: "numeric(7,4)", nullable: true),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                entered_by = table.Column<Guid>(type: "uuid", nullable: false),
                verified_by = table.Column<Guid>(type: "uuid", nullable: true),
                reason = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                version = table.Column<int>(type: "integer", nullable: false),
                stage_lines_json = table.Column<string>(type: "jsonb", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            }, constraints: table =>
            {
                table.PrimaryKey("pk_progress_entries", x => x.id);
                table.CheckConstraint("ck_progress_entry_method", "method IN ('quantity','stage','milestone')");
                table.CheckConstraint("ck_progress_entry_status", "status IN ('entered','verified','rejected')");
                table.CheckConstraint("ck_progress_entry_percentage", "reported_pct BETWEEN 0 AND 100 AND (verified_pct IS NULL OR verified_pct BETWEEN 0 AND 100)");
                table.ForeignKey("fk_progress_entries_activity", x => new { x.tenant_id, x.activity_id, x.project_id },
                    principalSchema: PlanningDbContext.Schema, principalTable: "activities",
                    principalColumns: new[] { "tenant_id", "id", "project_id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("fk_progress_entries_wp", x => new { x.tenant_id, x.work_package_id },
                    principalSchema: "core", principalTable: "work_packages",
                    principalColumns: new[] { "tenant_id", "id" }, onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("ix_progress_entries_tenant_project_status_date", "progress_entries",
            ["tenant_id", "project_id", "status", "entry_date"], schema: PlanningDbContext.Schema);
        migrationBuilder.CreateIndex("ix_progress_entries_tenant_id_entry_no", "progress_entries",
            ["tenant_id", "entry_no"], schema: PlanningDbContext.Schema, unique: true);
        migrationBuilder.CreateIndex("ix_progress_entries_tenant_activity_date", "progress_entries",
            ["tenant_id", "activity_id", "entry_date"], schema: PlanningDbContext.Schema);
        migrationBuilder.EnableTenantRowLevelSecurity(PlanningDbContext.Schema, "progress_entries");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableTenantRowLevelSecurity(PlanningDbContext.Schema, "progress_entries");
        migrationBuilder.DropTable("progress_entries", PlanningDbContext.Schema);
        migrationBuilder.DropIndex("ux_activities_tenant_id_project", "activities", PlanningDbContext.Schema);
    }
}
