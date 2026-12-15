using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTradeDefaultCostCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "default_cost_code_id",
                schema: "core",
                table: "trades",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_trades_tenant_id_default_cost_code_id",
                schema: "core",
                table: "trades",
                columns: new[] { "tenant_id", "default_cost_code_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_trades_cost_codes_tenant_id_default_cost_code_id",
                schema: "core",
                table: "trades",
                columns: new[] { "tenant_id", "default_cost_code_id" },
                principalSchema: "core",
                principalTable: "cost_codes",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_trades_cost_codes_tenant_id_default_cost_code_id",
                schema: "core",
                table: "trades");

            migrationBuilder.DropIndex(
                name: "ix_trades_tenant_id_default_cost_code_id",
                schema: "core",
                table: "trades");

            migrationBuilder.DropColumn(
                name: "default_cost_code_id",
                schema: "core",
                table: "trades");
        }
    }
}
