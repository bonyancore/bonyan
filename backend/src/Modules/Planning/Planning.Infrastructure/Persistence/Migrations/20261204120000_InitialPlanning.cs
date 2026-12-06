using Construction.Persistence.Migrations;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Planning.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlanningDbContext))]
[Migration("20261204120000_InitialPlanning")]
public sealed class InitialPlanning : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(name: PlanningDbContext.Schema);

        migrationBuilder.CreateTable(
            name: "schedules",
            schema: PlanningDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                start_date = table.Column<DateOnly>(type: "date", nullable: false),
                data_date = table.Column<DateOnly>(type: "date", nullable: false),
                finish_date = table.Column<DateOnly>(type: "date", nullable: true),
                is_dirty = table.Column<bool>(type: "boolean", nullable: false),
                last_calc_run_id = table.Column<Guid>(type: "uuid", nullable: true),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                revision = table.Column<int>(type: "integer", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_schedules", x => x.id);
                table.UniqueConstraint("ak_schedules_tenant_id_id", x => new { x.tenant_id, x.id });
                table.UniqueConstraint("ak_schedules_tenant_id_id_project_id", x => new { x.tenant_id, x.id, x.project_id });
                table.CheckConstraint("ck_schedules_status", "status IN ('active','frozen')");
                table.CheckConstraint("ck_schedules_data_date", "data_date >= start_date");
                table.ForeignKey(
                    name: "fk_schedules_core_projects",
                    columns: x => new { x.tenant_id, x.project_id },
                    principalSchema: "core",
                    principalTable: "projects",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "activities",
            schema: PlanningDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                schedule_id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                work_package_id = table.Column<Guid>(type: "uuid", nullable: true),
                zone_id = table.Column<Guid>(type: "uuid", nullable: true),
                parent_activity_id = table.Column<Guid>(type: "uuid", nullable: true),
                wbs_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                activity_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                name_ar = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                name_en = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                duration_days = table.Column<int>(type: "integer", nullable: false),
                planned_quantity = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                planned_start = table.Column<DateOnly>(type: "date", nullable: true),
                planned_finish = table.Column<DateOnly>(type: "date", nullable: true),
                early_start = table.Column<DateOnly>(type: "date", nullable: true),
                early_finish = table.Column<DateOnly>(type: "date", nullable: true),
                late_start = table.Column<DateOnly>(type: "date", nullable: true),
                late_finish = table.Column<DateOnly>(type: "date", nullable: true),
                total_float_days = table.Column<int>(type: "integer", nullable: true),
                is_critical = table.Column<bool>(type: "boolean", nullable: false),
                is_pinned = table.Column<bool>(type: "boolean", nullable: false),
                responsible_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_activities", x => x.id);
                table.UniqueConstraint("ak_activities_tenant_schedule_id", x => new { x.tenant_id, x.schedule_id, x.id });
                table.CheckConstraint("ck_activities_type", "type IN ('task','milestone','summary')");
                table.CheckConstraint("ck_activities_duration", "duration_days >= 0");
                table.CheckConstraint("ck_activities_quantity", "planned_quantity IS NULL OR planned_quantity >= 0");
                table.CheckConstraint("ck_activities_quantity_unit_pair", "(planned_quantity IS NULL) = (unit_code IS NULL)");
                table.CheckConstraint("ck_activities_planned_dates", "planned_finish IS NULL OR planned_start IS NULL OR planned_finish >= planned_start");
                table.ForeignKey(
                    name: "fk_activities_schedules_tenant_id_schedule_id",
                    columns: x => new { x.tenant_id, x.schedule_id, x.project_id },
                    principalSchema: PlanningDbContext.Schema,
                    principalTable: "schedules",
                    principalColumns: new[] { "tenant_id", "id", "project_id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_activities_parent_tenant_schedule_id",
                    columns: x => new { x.tenant_id, x.schedule_id, x.parent_activity_id },
                    principalSchema: PlanningDbContext.Schema,
                    principalTable: "activities",
                    principalColumns: new[] { "tenant_id", "schedule_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_activities_core_work_packages",
                    columns: x => new { x.tenant_id, x.work_package_id },
                    principalSchema: "core",
                    principalTable: "work_packages",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_activities_core_zones",
                    columns: x => new { x.tenant_id, x.zone_id },
                    principalSchema: "core",
                    principalTable: "zones",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "activity_dependencies",
            schema: PlanningDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                schedule_id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                predecessor_activity_id = table.Column<Guid>(type: "uuid", nullable: false),
                successor_activity_id = table.Column<Guid>(type: "uuid", nullable: false),
                type = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                lag_days = table.Column<int>(type: "integer", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_activity_dependencies", x => x.id);
                table.CheckConstraint("ck_activity_dependencies_type", "type IN ('fs','ss','ff','sf')");
                table.CheckConstraint("ck_activity_dependencies_lag", "lag_days BETWEEN -365 AND 365");
                table.CheckConstraint("ck_activity_dependencies_distinct_activities", "predecessor_activity_id <> successor_activity_id");
                table.ForeignKey(
                    name: "fk_activity_dependencies_schedules_tenant_id_schedule_id",
                    columns: x => new { x.tenant_id, x.schedule_id, x.project_id },
                    principalSchema: PlanningDbContext.Schema,
                    principalTable: "schedules",
                    principalColumns: new[] { "tenant_id", "id", "project_id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_activity_dependencies_predecessor",
                    columns: x => new { x.tenant_id, x.schedule_id, x.predecessor_activity_id },
                    principalSchema: PlanningDbContext.Schema,
                    principalTable: "activities",
                    principalColumns: new[] { "tenant_id", "schedule_id", "id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_activity_dependencies_successor",
                    columns: x => new { x.tenant_id, x.schedule_id, x.successor_activity_id },
                    principalSchema: PlanningDbContext.Schema,
                    principalTable: "activities",
                    principalColumns: new[] { "tenant_id", "schedule_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ux_schedules_tenant_project",
            table: "schedules",
            columns: ["tenant_id", "project_id"],
            schema: PlanningDbContext.Schema,
            unique: true);
        migrationBuilder.CreateIndex(
            name: "ux_activities_wbs",
            table: "activities",
            columns: ["tenant_id", "schedule_id", "wbs_code"],
            schema: PlanningDbContext.Schema,
            unique: true,
            filter: "NOT is_deleted");
        migrationBuilder.CreateIndex(
            name: "ux_activities_code",
            table: "activities",
            columns: ["tenant_id", "schedule_id", "activity_code"],
            schema: PlanningDbContext.Schema,
            unique: true,
            filter: "NOT is_deleted");
        migrationBuilder.CreateIndex(
            name: "ix_activities_tenant_schedule_parent",
            table: "activities",
            columns: ["tenant_id", "schedule_id", "parent_activity_id"],
            schema: PlanningDbContext.Schema);
        migrationBuilder.CreateIndex(
            name: "ux_activity_dependencies_pair",
            table: "activity_dependencies",
            columns: ["tenant_id", "schedule_id", "predecessor_activity_id", "successor_activity_id"],
            schema: PlanningDbContext.Schema,
            unique: true);
        migrationBuilder.CreateIndex(
            name: "ix_activity_dependencies_successor",
            table: "activity_dependencies",
            columns: ["tenant_id", "schedule_id", "successor_activity_id"],
            schema: PlanningDbContext.Schema);

        migrationBuilder.EnableTenantRowLevelSecurity(PlanningDbContext.Schema, "schedules");
        migrationBuilder.EnableTenantRowLevelSecurity(PlanningDbContext.Schema, "activities");
        migrationBuilder.EnableTenantRowLevelSecurity(PlanningDbContext.Schema, "activity_dependencies");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableTenantRowLevelSecurity(PlanningDbContext.Schema, "activity_dependencies");
        migrationBuilder.DisableTenantRowLevelSecurity(PlanningDbContext.Schema, "activities");
        migrationBuilder.DisableTenantRowLevelSecurity(PlanningDbContext.Schema, "schedules");
        migrationBuilder.DropTable(name: "activity_dependencies", schema: PlanningDbContext.Schema);
        migrationBuilder.DropTable(name: "activities", schema: PlanningDbContext.Schema);
        migrationBuilder.DropTable(name: "schedules", schema: PlanningDbContext.Schema);
    }
}
