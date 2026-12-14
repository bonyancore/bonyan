using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Planning.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlanningDbContext))]
[Migration("20261213120000_AddScheduleBaselines")]
public sealed class AddScheduleBaselines : Migration
{
    private static readonly string[] Tables = ["baselines", "baseline_activities", "baseline_planned_curve"];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE planning.schedules ADD COLUMN current_baseline_id uuid NULL;

            CREATE TABLE planning.baselines (
                id uuid NOT NULL CONSTRAINT pk_baselines PRIMARY KEY,
                tenant_id uuid NOT NULL,
                schedule_id uuid NOT NULL,
                project_id uuid NOT NULL,
                baseline_no character varying(64) NOT NULL,
                name character varying(200) NOT NULL,
                version integer NOT NULL,
                supersedes_id uuid NULL,
                is_current boolean NOT NULL,
                status character varying(16) NOT NULL,
                change_reason character varying(2000) NULL,
                reason_category character varying(32) NULL,
                weight_basis character varying(16) NULL,
                approved_at timestamp with time zone NULL,
                approved_by uuid NULL,
                created_at timestamp with time zone NOT NULL,
                created_by uuid NULL,
                updated_at timestamp with time zone NOT NULL,
                updated_by uuid NULL,
                CONSTRAINT ak_baselines_tenant_id_id UNIQUE (tenant_id, id),
                CONSTRAINT ck_baselines_status CHECK (status IN ('draft','approved','superseded','cancelled')),
                CONSTRAINT ck_baselines_current CHECK (NOT is_current OR status = 'approved'),
                CONSTRAINT fk_baselines_schedule FOREIGN KEY (tenant_id, schedule_id, project_id)
                    REFERENCES planning.schedules (tenant_id, id, project_id) ON DELETE RESTRICT
            );
            CREATE UNIQUE INDEX ux_baselines_number ON planning.baselines (tenant_id, baseline_no);
            CREATE UNIQUE INDEX ux_baselines_current ON planning.baselines (tenant_id, project_id) WHERE is_current;
            CREATE UNIQUE INDEX ux_baselines_draft ON planning.baselines (tenant_id, project_id) WHERE status = 'draft';

            CREATE TABLE planning.baseline_activities (
                id uuid NOT NULL CONSTRAINT pk_baseline_activities PRIMARY KEY,
                tenant_id uuid NOT NULL,
                baseline_id uuid NOT NULL,
                activity_id uuid NOT NULL,
                activity_code character varying(64) NOT NULL,
                wbs_code character varying(64) NOT NULL,
                name_ar text NULL,
                name_en text NULL,
                activity_type character varying(16) NOT NULL,
                work_package_id uuid NULL,
                zone_id uuid NULL,
                planned_start date NULL,
                planned_finish date NULL,
                duration_days integer NOT NULL,
                planned_quantity numeric(18,4) NULL,
                unit_code text NULL,
                weight numeric(18,6) NOT NULL,
                total_float_days integer NULL,
                is_critical boolean NOT NULL,
                CONSTRAINT fk_baseline_activities_baseline FOREIGN KEY (tenant_id, baseline_id)
                    REFERENCES planning.baselines (tenant_id, id) ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX ux_baseline_activities ON planning.baseline_activities (tenant_id, baseline_id, activity_id);
            CREATE INDEX ix_baseline_activities_wp ON planning.baseline_activities (tenant_id, baseline_id, work_package_id);

            CREATE TABLE planning.baseline_planned_curve (
                id uuid NOT NULL CONSTRAINT pk_baseline_planned_curve PRIMARY KEY,
                tenant_id uuid NOT NULL,
                baseline_id uuid NOT NULL,
                project_id uuid NOT NULL,
                work_package_id uuid NULL,
                point_date date NOT NULL,
                planned_pct numeric(7,4) NOT NULL CHECK (planned_pct >= 0 AND planned_pct <= 100),
                CONSTRAINT fk_baseline_curve_baseline FOREIGN KEY (tenant_id, baseline_id)
                    REFERENCES planning.baselines (tenant_id, id) ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX ux_baseline_curve ON planning.baseline_planned_curve
                (tenant_id, baseline_id, coalesce(work_package_id, '00000000-0000-0000-0000-000000000000'::uuid), point_date);
            """);

        foreach (var table in Tables)
            migrationBuilder.EnableTenantRowLevelSecurity(PlanningDbContext.Schema, table);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var table in Tables)
            migrationBuilder.DisableTenantRowLevelSecurity(PlanningDbContext.Schema, table);
        migrationBuilder.Sql("""
            DROP TABLE planning.baseline_planned_curve;
            DROP TABLE planning.baseline_activities;
            DROP TABLE planning.baselines;
            ALTER TABLE planning.schedules DROP COLUMN current_baseline_id;
            """);
    }
}
