using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cost.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCost : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "cost");

            migrationBuilder.CreateTable(
                name: "budgets",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    supersedes_id = table.Column<Guid>(type: "uuid", nullable: true),
                    change_reason = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_current = table.Column<bool>(type: "boolean", nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    approval_instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    submitted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rejection_reason = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_budgets", x => x.id);
                    table.UniqueConstraint("ak_budgets_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_budgets_currency", "char_length(currency) = 3 AND currency = upper(currency)");
                    table.CheckConstraint("ck_budgets_status", "status IN ('draft','submitted','approved','rejected','superseded','cancelled')");
                    table.CheckConstraint("ck_budgets_total_non_negative", "total_amount >= 0");
                    table.CheckConstraint("ck_budgets_version_positive", "version >= 1");
                });

            migrationBuilder.CreateTable(
                name: "budget_lines",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    budget_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cost_code_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    labour = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    subcontract = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    equipment = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    other = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    budget_qty = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                    budget_unit_rate = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                    unit_code = table.Column<string>(type: "text", nullable: true),
                    reference_status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_budget_lines", x => x.id);
                    table.CheckConstraint("ck_budget_lines_categories_non_negative", "material >= 0 AND labour >= 0 AND subcontract >= 0 AND equipment >= 0 AND other >= 0");
                    table.CheckConstraint("ck_budget_lines_qty_rate_non_negative", "(budget_qty IS NULL OR budget_qty >= 0) AND (budget_unit_rate IS NULL OR budget_unit_rate >= 0)");
                    table.CheckConstraint("ck_budget_lines_qty_rate_pair", "(budget_qty IS NULL) = (budget_unit_rate IS NULL)");
                    table.CheckConstraint("ck_budget_lines_reference_status", "reference_status IN ('unverified','verified')");
                    table.CheckConstraint("ck_budget_lines_total_is_sum", "total_amount = material + labour + subcontract + equipment + other");
                    table.CheckConstraint("ck_budget_lines_value_within_total", "budget_qty IS NULL OR round(budget_qty * budget_unit_rate, 4) <= total_amount");
                    table.ForeignKey(
                        name: "fk_budget_lines_budgets_tenant_id_budget_id",
                        columns: x => new { x.tenant_id, x.budget_id },
                        principalSchema: "cost",
                        principalTable: "budgets",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_budget_lines_tenant_budget",
                schema: "cost",
                table: "budget_lines",
                columns: new[] { "tenant_id", "budget_id" });

            migrationBuilder.CreateIndex(
                name: "ux_budget_lines_budget_wp_cost_code",
                schema: "cost",
                table: "budget_lines",
                columns: new[] { "tenant_id", "budget_id", "work_package_id", "cost_code_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_budgets_tenant_id_id",
                schema: "cost",
                table: "budgets",
                columns: new[] { "tenant_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_budgets_tenant_status_created",
                schema: "cost",
                table: "budgets",
                columns: new[] { "tenant_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_budget_draft",
                schema: "cost",
                table: "budgets",
                columns: new[] { "tenant_id", "project_id" },
                unique: true,
                filter: "status = 'draft'");

            migrationBuilder.CreateIndex(
                name: "ux_budget_version",
                schema: "cost",
                table: "budgets",
                columns: new[] { "tenant_id", "project_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_budgets_tenant_number",
                schema: "cost",
                table: "budgets",
                columns: new[] { "tenant_id", "number" },
                unique: true,
                filter: "number IS NOT NULL");

            // EF Core merges indexes that cover the same column set, so the "one current budget"
            // index is created here explicitly (decision D-201-8 in the CST-201 report).
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX ux_budget_current ON cost.budgets (tenant_id, project_id) WHERE is_current;");

            // An approved (or submitted) budget is frozen: its lines may only change while draft.
            migrationBuilder.Sql("""
                CREATE FUNCTION cost.reject_line_change_on_non_draft() RETURNS trigger
                LANGUAGE plpgsql AS $$
                DECLARE
                    budget_status text;
                BEGIN
                    SELECT status INTO budget_status
                    FROM cost.budgets
                    WHERE id = COALESCE(NEW.budget_id, OLD.budget_id);

                    IF budget_status IS DISTINCT FROM 'draft' THEN
                        RAISE EXCEPTION 'cost.budget_not_editable: lines of a % budget cannot be changed', budget_status
                            USING ERRCODE = 'check_violation';
                    END IF;

                    RETURN COALESCE(NEW, OLD);
                END $$;
                """);

            migrationBuilder.Sql("""
                CREATE TRIGGER trg_budget_lines_frozen
                AFTER INSERT OR UPDATE OR DELETE ON cost.budget_lines
                FOR EACH ROW EXECUTE FUNCTION cost.reject_line_change_on_non_draft();
                """);

            migrationBuilder.EnableTenantRowLevelSecurity("cost", "budgets");
            migrationBuilder.EnableTenantRowLevelSecurity("cost", "budget_lines");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("cost", "budget_lines");
            migrationBuilder.DisableTenantRowLevelSecurity("cost", "budgets");

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_budget_lines_frozen ON cost.budget_lines;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS cost.reject_line_change_on_non_draft();");
            migrationBuilder.Sql("DROP INDEX IF EXISTS cost.ux_budget_current;");

            migrationBuilder.DropTable(
                name: "budget_lines",
                schema: "cost");

            migrationBuilder.DropTable(
                name: "budgets",
                schema: "cost");
        }
    }
}
