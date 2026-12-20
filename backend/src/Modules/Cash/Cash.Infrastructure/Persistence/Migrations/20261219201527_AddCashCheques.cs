using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCashCheques : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cheques",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bank_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    direction = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    cheque_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    bank_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    counterparty_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    counterparty_party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    issue_date = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status_date = table.Column<DateOnly>(type: "date", nullable: true),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cheques", x => x.id);
                    table.CheckConstraint("ck_cheques_amount", "amount > 0");
                    table.CheckConstraint("ck_cheques_dates", "due_date >= issue_date");
                    table.CheckConstraint("ck_cheques_direction", "direction IN ('issued','received')");
                    table.CheckConstraint("ck_cheques_status", "status IN ('pending','deposited','cleared','bounced','cancelled')");
                    table.ForeignKey(
                        name: "fk_cheques_bank_accounts_bank_account_id",
                        column: x => x.bank_account_id,
                        principalSchema: "cash",
                        principalTable: "bank_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cheques_bank_account_id",
                schema: "cash",
                table: "cheques",
                column: "bank_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_cheques_status_due",
                schema: "cash",
                table: "cheques",
                columns: new[] { "tenant_id", "status", "due_date" });

            migrationBuilder.CreateIndex(
                name: "uq_cheques_number",
                schema: "cash",
                table: "cheques",
                columns: new[] { "tenant_id", "direction", "bank_name", "cheque_number" },
                unique: true);

            migrationBuilder.EnableTenantRowLevelSecurity("cash", "cheques");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("cash", "cheques");

            migrationBuilder.DropTable(
                name: "cheques",
                schema: "cash");
        }
    }
}
