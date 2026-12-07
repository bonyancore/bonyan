using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cost.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCostPeriods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cost_periods",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    month = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    prepared_by = table.Column<Guid>(type: "uuid", nullable: true),
                    prepared_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reopened_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reopened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reopen_reason = table.Column<string>(type: "text", nullable: true),
                    snapshot_version = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cost_periods", x => x.id);
                    table.CheckConstraint("ck_cost_periods_month", "month BETWEEN 1 AND 12");
                    table.CheckConstraint("ck_cost_periods_snapshot_version", "snapshot_version >= 0");
                    table.CheckConstraint("ck_cost_periods_status", "status IN ('open','closed','reopened')");
                    table.CheckConstraint("ck_cost_periods_year", "year BETWEEN 1 AND 9999");
                });

            migrationBuilder.CreateTable(
                name: "cost_settings",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    late_posting_policy = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cost_settings", x => x.id);
                    table.CheckConstraint("ck_cost_settings_late_policy", "late_posting_policy IN ('roll_forward','suspend')");
                });

            migrationBuilder.CreateTable(
                name: "period_snapshots",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    snapshot_version = table.Column<int>(type: "integer", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    totals = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_snapshots", x => x.id);
                    table.CheckConstraint("ck_period_snapshots_version", "snapshot_version >= 1");
                });

            migrationBuilder.CreateIndex(
                name: "ix_cost_periods_tenant_project_status_month",
                schema: "cost",
                table: "cost_periods",
                columns: new[] { "tenant_id", "project_id", "status", "year", "month" });

            migrationBuilder.CreateIndex(
                name: "ux_cost_periods_tenant_project_month",
                schema: "cost",
                table: "cost_periods",
                columns: new[] { "tenant_id", "project_id", "year", "month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_cost_settings_tenant",
                schema: "cost",
                table: "cost_settings",
                column: "tenant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_period_snapshots_tenant_period_version",
                schema: "cost",
                table: "period_snapshots",
                columns: new[] { "tenant_id", "period_id", "snapshot_version" },
                unique: true);

            // Forced RLS on every tenant table (spec 00 §4.3): a session must carry app.tenant_id or
            // it sees nothing, and the policy is checked on write too.
            migrationBuilder.EnableTenantRowLevelSecurity("cost", "cost_periods");
            migrationBuilder.EnableTenantRowLevelSecurity("cost", "period_snapshots");
            migrationBuilder.EnableTenantRowLevelSecurity("cost", "cost_settings");

            // Snapshots are append-only: a reopen followed by a re-close writes a new row and the
            // earlier signed-off totals stay exactly as they were. Default privileges give `app` full
            // DML on new tables, so both a REVOKE and a blocking trigger are needed.
            migrationBuilder.Sql("""
                REVOKE UPDATE, DELETE, TRUNCATE ON cost.period_snapshots FROM app;

                CREATE OR REPLACE FUNCTION cost.guard_period_snapshots()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'cost.period_snapshots is append-only (attempted %).', TG_OP
                        USING ERRCODE = 'restrict_violation';
                END;
                $$;

                CREATE TRIGGER trg_period_snapshots_no_update
                    BEFORE UPDATE OR DELETE ON cost.period_snapshots
                    FOR EACH ROW EXECUTE FUNCTION cost.guard_period_snapshots();

                CREATE TRIGGER trg_period_snapshots_no_truncate
                    BEFORE TRUNCATE ON cost.period_snapshots
                    FOR EACH STATEMENT EXECUTE FUNCTION cost.guard_period_snapshots();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_period_snapshots_no_truncate ON cost.period_snapshots;
                DROP TRIGGER IF EXISTS trg_period_snapshots_no_update ON cost.period_snapshots;
                DROP FUNCTION IF EXISTS cost.guard_period_snapshots();
                """);

            migrationBuilder.DisableTenantRowLevelSecurity("cost", "cost_settings");
            migrationBuilder.DisableTenantRowLevelSecurity("cost", "period_snapshots");
            migrationBuilder.DisableTenantRowLevelSecurity("cost", "cost_periods");

            migrationBuilder.DropTable(
                name: "cost_periods",
                schema: "cost");

            migrationBuilder.DropTable(
                name: "cost_settings",
                schema: "cost");

            migrationBuilder.DropTable(
                name: "period_snapshots",
                schema: "cost");
        }
    }
}
