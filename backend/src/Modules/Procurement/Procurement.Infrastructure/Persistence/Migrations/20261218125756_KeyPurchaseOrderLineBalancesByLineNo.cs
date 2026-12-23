using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KeyPurchaseOrderLineBalancesByLineNo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "pk_purchase_order_line_balances",
                schema: "procurement",
                table: "purchase_order_line_balances");

            migrationBuilder.DropIndex(
                name: "ix_procurement_po_line_balances_tenant_po",
                schema: "procurement",
                table: "purchase_order_line_balances");

            migrationBuilder.AddPrimaryKey(
                name: "pk_purchase_order_line_balances",
                schema: "procurement",
                table: "purchase_order_line_balances",
                columns: new[] { "tenant_id", "purchase_order_id", "line_no" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "pk_purchase_order_line_balances",
                schema: "procurement",
                table: "purchase_order_line_balances");

            migrationBuilder.AddPrimaryKey(
                name: "pk_purchase_order_line_balances",
                schema: "procurement",
                table: "purchase_order_line_balances",
                columns: new[] { "tenant_id", "purchase_order_line_id" });

            migrationBuilder.CreateIndex(
                name: "ix_procurement_po_line_balances_tenant_po",
                schema: "procurement",
                table: "purchase_order_line_balances",
                columns: new[] { "tenant_id", "purchase_order_id" });
        }
    }
}
