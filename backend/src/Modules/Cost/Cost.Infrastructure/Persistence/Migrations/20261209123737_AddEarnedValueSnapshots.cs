using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cost.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEarnedValueSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "earned_value_snapshots",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_package_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status_date = table.Column<DateOnly>(type: "date", nullable: false),
                    formula_version = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    budget_id = table.Column<Guid>(type: "uuid", nullable: false),
                    budget_version = table.Column<int>(type: "integer", nullable: false),
                    baseline_id = table.Column<Guid>(type: "uuid", nullable: true),
                    baseline_version = table.Column<int>(type: "integer", nullable: true),
                    bac = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    planned_percent = table.Column<decimal>(type: "numeric(9,4)", nullable: true),
                    progress_record_id = table.Column<Guid>(type: "uuid", nullable: true),
                    progress_version = table.Column<int>(type: "integer", nullable: true),
                    actual_percent = table.Column<decimal>(type: "numeric(9,4)", nullable: false),
                    accrued_cost = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    pv = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                    ev = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    cv = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    sv = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                    cpi = table.Column<decimal>(type: "numeric(9,8)", nullable: true),
                    spi = table.Column<decimal>(type: "numeric(9,8)", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_earned_value_snapshots", x => x.id);
                    table.CheckConstraint("ck_earned_value_snapshots_bac", "bac >= 0");
                    table.CheckConstraint("ck_earned_value_snapshots_budget_version", "budget_version >= 1");
                    table.CheckConstraint("ck_earned_value_snapshots_percent", "actual_percent BETWEEN 0 AND 100 AND (planned_percent IS NULL OR planned_percent BETWEEN 0 AND 100)");
                });

            migrationBuilder.CreateIndex(
                name: "ix_earned_value_snapshots_tenant_project_date",
                schema: "cost",
                table: "earned_value_snapshots",
                columns: new[] { "tenant_id", "project_id", "status_date" });

            // Forced RLS: a stored calculation is tenant data, and a session without app.tenant_id sees nothing.
            migrationBuilder.EnableTenantRowLevelSecurity("cost", "earned_value_snapshots");

            // One stored calculation per project, work package, status date and formula version, so a
            // repeated request cannot store the same figure twice (BR-CST-36). Null work packages need
            // a sentinel because PostgreSQL treats NULLs as distinct in a unique index.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_earned_value_snapshots_calculation
                    ON cost.earned_value_snapshots (
                        tenant_id,
                        project_id,
                        COALESCE(work_package_id, '00000000-0000-0000-0000-000000000000'::uuid),
                        status_date,
                        formula_version);

                -- BR-CST-36: a stored calculation is never edited or deleted. The REVOKE blocks the
                -- app role; the triggers block even a session that was granted the privilege.
                REVOKE UPDATE, DELETE, TRUNCATE ON cost.earned_value_snapshots FROM app;

                CREATE OR REPLACE FUNCTION cost.guard_earned_value_snapshots()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'cost.earned_value_snapshots is append-only (attempted %).', TG_OP
                        USING ERRCODE = 'restrict_violation';
                END;
                $$;

                CREATE TRIGGER trg_earned_value_snapshots_no_update
                    BEFORE UPDATE OR DELETE ON cost.earned_value_snapshots
                    FOR EACH ROW EXECUTE FUNCTION cost.guard_earned_value_snapshots();

                CREATE TRIGGER trg_earned_value_snapshots_no_truncate
                    BEFORE TRUNCATE ON cost.earned_value_snapshots
                    FOR EACH STATEMENT EXECUTE FUNCTION cost.guard_earned_value_snapshots();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_earned_value_snapshots_no_truncate ON cost.earned_value_snapshots;
                DROP TRIGGER IF EXISTS trg_earned_value_snapshots_no_update ON cost.earned_value_snapshots;
                DROP FUNCTION IF EXISTS cost.guard_earned_value_snapshots();
                """);

            migrationBuilder.DisableTenantRowLevelSecurity("cost", "earned_value_snapshots");

            migrationBuilder.DropTable(
                name: "earned_value_snapshots",
                schema: "cost");
        }
    }
}
