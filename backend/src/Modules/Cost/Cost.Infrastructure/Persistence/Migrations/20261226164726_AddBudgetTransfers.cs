using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cost.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBudgetTransfers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "budget_transfers",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    budget_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_budget_transfers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "budget_transfer_lines",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transfer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    budget_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delta_amount = table.Column<decimal>(type: "numeric(18,4)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_budget_transfer_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_budget_transfer_lines_budget_transfers_transfer_id",
                        column: x => x.transfer_id,
                        principalSchema: "cost",
                        principalTable: "budget_transfers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_budget_transfer_lines_transfer",
                schema: "cost",
                table: "budget_transfer_lines",
                column: "transfer_id");

            migrationBuilder.CreateIndex(
                name: "ix_budget_transfers_tenant_budget",
                schema: "cost",
                table: "budget_transfers",
                columns: new[] { "tenant_id", "budget_id" });

            migrationBuilder.EnableTenantRowLevelSecurity(CostDbContext.Schema, "budget_transfers");
            migrationBuilder.EnableTenantRowLevelSecurity(CostDbContext.Schema, "budget_transfer_lines");
        }
        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity(CostDbContext.Schema, "budget_transfer_lines");
            migrationBuilder.DisableTenantRowLevelSecurity(CostDbContext.Schema, "budget_transfers");

            migrationBuilder.DropTable(
                name: "budget_transfer_lines",
                schema: "cost");

            migrationBuilder.DropTable(
                name: "budget_transfers",
                schema: "cost");
        }
    }
}
