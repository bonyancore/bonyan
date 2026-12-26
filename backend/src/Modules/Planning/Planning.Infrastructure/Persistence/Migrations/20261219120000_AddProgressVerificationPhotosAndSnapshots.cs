using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Planning.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlanningDbContext))]
[Migration("20261219120000_AddProgressVerificationPhotosAndSnapshots")]
public sealed class AddProgressVerificationPhotosAndSnapshots : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE planning.planning_settings
                ADD COLUMN verification_required BOOLEAN NOT NULL DEFAULT TRUE;
            ALTER TABLE planning.planning_settings
                ADD COLUMN photo_required_for_progress BOOLEAN NOT NULL DEFAULT TRUE;
            ALTER TABLE planning.planning_settings
                ADD COLUMN photo_required_min_delta_pct NUMERIC(7,4) NOT NULL DEFAULT 5;
            ALTER TABLE planning.planning_settings
                ADD CONSTRAINT ck_planning_settings_photo_threshold
                CHECK (photo_required_min_delta_pct BETWEEN 0 AND 100);
            ALTER TABLE planning.progress_entries
                ADD COLUMN photo_file_ids_json JSONB NOT NULL DEFAULT '[]'::jsonb;
            ALTER TABLE planning.progress_entries
                ADD COLUMN auto_verified BOOLEAN NOT NULL DEFAULT FALSE;
            """);

        migrationBuilder.CreateTable(
            name: "progress_snapshots", schema: PlanningDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                snapshot_date = table.Column<DateOnly>(type: "date", nullable: false),
                planned_pct = table.Column<decimal>(type: "numeric(7,4)", nullable: true),
                reported_pct = table.Column<decimal>(type: "numeric(7,4)", nullable: false),
                verified_pct = table.Column<decimal>(type: "numeric(7,4)", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_progress_snapshots", x => x.id);
                table.CheckConstraint("ck_progress_snapshot_planned_pct",
                    "planned_pct IS NULL OR (planned_pct BETWEEN 0 AND 100)");
                table.CheckConstraint("ck_progress_snapshot_reported_pct", "reported_pct BETWEEN 0 AND 100");
                table.CheckConstraint("ck_progress_snapshot_verified_pct", "verified_pct BETWEEN 0 AND 100");
                table.ForeignKey("fk_progress_snapshots_core_projects", x => new { x.tenant_id, x.project_id },
                    principalSchema: "core", principalTable: "projects", principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("ux_progress_snapshots_tenant_project_date", "progress_snapshots",
            ["tenant_id", "project_id", "snapshot_date"], schema: PlanningDbContext.Schema, unique: true);
        migrationBuilder.EnableTenantRowLevelSecurity(PlanningDbContext.Schema, "progress_snapshots");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableTenantRowLevelSecurity(PlanningDbContext.Schema, "progress_snapshots");
        migrationBuilder.DropTable("progress_snapshots", PlanningDbContext.Schema);
        migrationBuilder.Sql("""
            ALTER TABLE planning.progress_entries DROP COLUMN IF EXISTS auto_verified;
            ALTER TABLE planning.progress_entries DROP COLUMN IF EXISTS photo_file_ids_json;
            ALTER TABLE planning.planning_settings DROP CONSTRAINT IF EXISTS ck_planning_settings_photo_threshold;
            ALTER TABLE planning.planning_settings DROP COLUMN IF EXISTS photo_required_min_delta_pct;
            ALTER TABLE planning.planning_settings DROP COLUMN IF EXISTS photo_required_for_progress;
            ALTER TABLE planning.planning_settings DROP COLUMN IF EXISTS verification_required;
            """);
    }
}
