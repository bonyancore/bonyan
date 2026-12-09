using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cost.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCostLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cost_entries",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_package_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cost_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cost_category = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    measure = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    entry_kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    fx_rate = table.Column<decimal>(type: "numeric(18,8)", nullable: false),
                    amount_base = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    vat_amount_base = table.Column<decimal>(type: "numeric(18,4)", nullable: false, defaultValue: 0m),
                    posting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    original_posting_date = table.Column<DateOnly>(type: "date", nullable: true),
                    is_late_posting = table.Column<bool>(type: "boolean", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_type = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_version = table.Column<int>(type: "integer", nullable: false),
                    posting_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    reverses_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    group_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cost_entries", x => x.id);
                    table.CheckConstraint("ck_cost_entries_amount_nonzero", "amount <> 0");
                    table.CheckConstraint("ck_cost_entries_category", "cost_category IS NULL OR cost_category IN ('material','labour','subcontract','equipment','other','unclassified')");
                    table.CheckConstraint("ck_cost_entries_entry_kind", "entry_kind IN ('commitment','commitment_change','commitment_release','commitment_consumed','accrual','accrual_trueup','manual_accrual','accrual_auto_reversal','invoice','payment','backcharge','reversal','reclass')");
                    table.CheckConstraint("ck_cost_entries_fx_rate", "fx_rate > 0");
                    table.CheckConstraint("ck_cost_entries_measure", "measure IN ('committed','accrued','invoiced','paid')");
                    table.CheckConstraint("ck_cost_entries_sign", "sign(amount) = sign(amount_base)");
                    table.CheckConstraint("ck_cost_entries_source_version", "source_version >= 1");
                    table.CheckConstraint("ck_cost_entries_vat", "vat_amount_base >= 0");
                });

            migrationBuilder.CreateTable(
                name: "posting_suspense",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: true),
                    measure = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    entry_kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    fx_rate = table.Column<decimal>(type: "numeric(18,8)", nullable: true),
                    vat_amount_base = table.Column<decimal>(type: "numeric(18,4)", nullable: false, defaultValue: 0m),
                    posting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    source_type = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_version = table.Column<int>(type: "integer", nullable: false),
                    posting_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_posting_suspense", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cost_entries_tenant_project_period_measure",
                schema: "cost",
                table: "cost_entries",
                columns: new[] { "tenant_id", "project_id", "period_id", "measure" });

            migrationBuilder.CreateIndex(
                name: "ix_cost_entries_tenant_project_wp_cc_measure",
                schema: "cost",
                table: "cost_entries",
                columns: new[] { "tenant_id", "project_id", "work_package_id", "cost_code_id", "measure" });

            migrationBuilder.CreateIndex(
                name: "ux_cost_entries_reverses_entry",
                schema: "cost",
                table: "cost_entries",
                column: "reverses_entry_id",
                unique: true,
                filter: "reverses_entry_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_cost_entries_tenant_posting_key",
                schema: "cost",
                table: "cost_entries",
                columns: new[] { "tenant_id", "posting_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_posting_suspense_tenant_project_date",
                schema: "cost",
                table: "posting_suspense",
                columns: new[] { "tenant_id", "project_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ux_posting_suspense_tenant_posting_key",
                schema: "cost",
                table: "posting_suspense",
                columns: new[] { "tenant_id", "posting_key" },
                unique: true);

            // Forced RLS: both tables are tenant data, and a session without app.tenant_id sees nothing.
            migrationBuilder.EnableTenantRowLevelSecurity("cost", "cost_entries");
            migrationBuilder.EnableTenantRowLevelSecurity("cost", "posting_suspense");

            // Append-only (spec 08 §4.3, BR-CST-11): a posted cost is never edited or deleted. The
            // REVOKE blocks the app role, and the triggers block even a session that was granted the
            // privilege, so a correction can only be a reversal row that points at the original.
            migrationBuilder.Sql("""
                REVOKE UPDATE, DELETE, TRUNCATE ON cost.cost_entries FROM app;

                CREATE OR REPLACE FUNCTION cost.guard_cost_entries()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'cost.cost_entries is append-only (attempted %).', TG_OP
                        USING ERRCODE = 'restrict_violation';
                END;
                $$;

                CREATE TRIGGER trg_cost_entries_no_update
                    BEFORE UPDATE OR DELETE ON cost.cost_entries
                    FOR EACH ROW EXECUTE FUNCTION cost.guard_cost_entries();

                CREATE TRIGGER trg_cost_entries_no_truncate
                    BEFORE TRUNCATE ON cost.cost_entries
                    FOR EACH STATEMENT EXECUTE FUNCTION cost.guard_cost_entries();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_cost_entries_no_truncate ON cost.cost_entries;
                DROP TRIGGER IF EXISTS trg_cost_entries_no_update ON cost.cost_entries;
                DROP FUNCTION IF EXISTS cost.guard_cost_entries();
                """);

            migrationBuilder.DisableTenantRowLevelSecurity("cost", "posting_suspense");
            migrationBuilder.DisableTenantRowLevelSecurity("cost", "cost_entries");

            migrationBuilder.DropTable(
                name: "cost_entries",
                schema: "cost");

            migrationBuilder.DropTable(
                name: "posting_suspense",
                schema: "cost");
        }
    }
}
