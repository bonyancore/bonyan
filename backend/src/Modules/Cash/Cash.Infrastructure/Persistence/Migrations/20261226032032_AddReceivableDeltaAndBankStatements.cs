using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReceivableDeltaAndBankStatements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "write_off_reason",
                schema: "cash",
                table: "receivables",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "written_off",
                schema: "cash",
                table: "receivables",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "written_off_amount_base",
                schema: "cash",
                table: "receivables",
                type: "numeric(18,4)",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "written_off_date",
                schema: "cash",
                table: "receivables",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "bank_statement_lines",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    statement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    transaction_date = table.Column<DateOnly>(type: "date", nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    matched_payable_id = table.Column<Guid>(type: "uuid", nullable: true),
                    matched_receivable_id = table.Column<Guid>(type: "uuid", nullable: true),
                    match_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    matched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    matched_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bank_statement_lines", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "bank_statements",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bank_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    statement_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    file_name = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: true),
                    statement_date = table.Column<DateOnly>(type: "date", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    opening_balance = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    closing_balance = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    net_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    computed_closing_balance = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    variance = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    is_reconciled = table.Column<bool>(type: "boolean", nullable: false),
                    line_count = table.Column<int>(type: "integer", nullable: false),
                    imported_by = table.Column<Guid>(type: "uuid", nullable: false),
                    imported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bank_statements", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "receivable_date_overrides",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receivable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    old_expected_date = table.Column<DateOnly>(type: "date", nullable: false),
                    new_expected_date = table.Column<DateOnly>(type: "date", nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_receivable_date_overrides", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "receivable_follow_ups",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receivable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    next_follow_up_date = table.Column<DateOnly>(type: "date", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    row_version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_receivable_follow_ups", x => x.id);
                    table.CheckConstraint("ck_receivable_follow_ups_status", "status IN ('open','contacted','promised','resolved','cancelled')");
                });

            migrationBuilder.CreateTable(
                name: "receivable_write_offs",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receivable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount_base = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    approval_instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    executed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    executed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    row_version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_receivable_write_offs", x => x.id);
                    table.CheckConstraint("ck_receivable_write_offs_status", "status IN ('pending','approved','rejected','executed')");
                });

            migrationBuilder.CreateIndex(
                name: "ux_bank_statement_lines_payable",
                schema: "cash",
                table: "bank_statement_lines",
                columns: new[] { "tenant_id", "matched_payable_id" },
                unique: true,
                filter: "matched_payable_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_bank_statement_lines_receivable",
                schema: "cash",
                table: "bank_statement_lines",
                columns: new[] { "tenant_id", "matched_receivable_id" },
                unique: true,
                filter: "matched_receivable_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_bank_statement_lines_statement_number",
                schema: "cash",
                table: "bank_statement_lines",
                columns: new[] { "tenant_id", "statement_id", "line_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_bank_statements_tenant_account_date",
                schema: "cash",
                table: "bank_statements",
                columns: new[] { "tenant_id", "bank_account_id", "statement_date" });

            migrationBuilder.CreateIndex(
                name: "ix_bank_statements_tenant_reference",
                schema: "cash",
                table: "bank_statements",
                columns: new[] { "tenant_id", "statement_reference" });

            migrationBuilder.CreateIndex(
                name: "ix_receivable_date_overrides_tenant_receivable_time",
                schema: "cash",
                table: "receivable_date_overrides",
                columns: new[] { "tenant_id", "receivable_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_receivable_follow_ups_tenant_next_date",
                schema: "cash",
                table: "receivable_follow_ups",
                columns: new[] { "tenant_id", "next_follow_up_date" });

            migrationBuilder.CreateIndex(
                name: "ix_receivable_follow_ups_tenant_receivable_time",
                schema: "cash",
                table: "receivable_follow_ups",
                columns: new[] { "tenant_id", "receivable_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_receivable_write_offs_tenant_receivable_status",
                schema: "cash",
                table: "receivable_write_offs",
                columns: new[] { "tenant_id", "receivable_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_receivable_write_offs_approval_instance",
                schema: "cash",
                table: "receivable_write_offs",
                columns: new[] { "tenant_id", "approval_instance_id" },
                unique: true,
                filter: "approval_instance_id IS NOT NULL");

            foreach (var table in new[]
                     {
                         "receivable_date_overrides", "receivable_follow_ups", "receivable_write_offs",
                         "bank_statements", "bank_statement_lines"
                     })
            {
                migrationBuilder.EnableTenantRowLevelSecurity("cash", table);
            }

            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT FROM pg_roles WHERE rolname = 'app') THEN
                        GRANT SELECT, INSERT, UPDATE, DELETE ON
                            cash.receivable_date_overrides,
                            cash.receivable_follow_ups,
                            cash.receivable_write_offs,
                            cash.bank_statements,
                            cash.bank_statement_lines
                        TO app;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in new[]
                     {
                         "receivable_date_overrides", "receivable_follow_ups", "receivable_write_offs",
                         "bank_statements", "bank_statement_lines"
                     })
            {
                migrationBuilder.DisableTenantRowLevelSecurity("cash", table);
            }

            migrationBuilder.DropTable(
                name: "bank_statement_lines",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "bank_statements",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "receivable_date_overrides",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "receivable_follow_ups",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "receivable_write_offs",
                schema: "cash");

            migrationBuilder.DropColumn(
                name: "write_off_reason",
                schema: "cash",
                table: "receivables");

            migrationBuilder.DropColumn(
                name: "written_off",
                schema: "cash",
                table: "receivables");

            migrationBuilder.DropColumn(
                name: "written_off_amount_base",
                schema: "cash",
                table: "receivables");

            migrationBuilder.DropColumn(
                name: "written_off_date",
                schema: "cash",
                table: "receivables");
        }
    }
}
