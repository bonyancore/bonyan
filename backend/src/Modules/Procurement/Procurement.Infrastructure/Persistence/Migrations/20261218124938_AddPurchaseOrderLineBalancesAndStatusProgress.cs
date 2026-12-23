using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseOrderLineBalancesAndStatusProgress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_purchase_orders_status",
                schema: "procurement",
                table: "purchase_orders");

            migrationBuilder.CreateTable(
                name: "purchase_order_line_balances",
                schema: "procurement",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    ordered_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    received_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    invoiced_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    ordered_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    received_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    invoiced_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    paid_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_order_line_balances", x => new { x.tenant_id, x.purchase_order_line_id });
                    table.CheckConstraint("ck_purchase_order_line_balances_amounts", "ordered_qty > 0 AND ordered_amount >= 0 AND received_qty >= 0 AND invoiced_qty >= 0 AND received_amount >= 0 AND invoiced_amount >= 0 AND paid_amount >= 0");
                    table.ForeignKey(
                        name: "fk_purchase_order_line_balances_purchase_orders_tenant_id_purc",
                        columns: x => new { x.tenant_id, x.purchase_order_id },
                        principalSchema: "procurement",
                        principalTable: "purchase_orders",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchase_orders_status",
                schema: "procurement",
                table: "purchase_orders",
                sql: "status IN ('draft', 'pending_approval', 'approved', 'issued', 'acknowledged', 'partly_received', 'received', 'invoiced', 'paid', 'cancelled', 'closed')");

            migrationBuilder.CreateIndex(
                name: "ix_procurement_po_line_balances_tenant_po",
                schema: "procurement",
                table: "purchase_order_line_balances",
                columns: new[] { "tenant_id", "purchase_order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_procurement_po_line_balances_tenant_project_supplier",
                schema: "procurement",
                table: "purchase_order_line_balances",
                columns: new[] { "tenant_id", "project_id", "supplier_id" });

            migrationBuilder.EnableTenantRowLevelSecurity("procurement", "purchase_order_line_balances");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("procurement", "purchase_order_line_balances");

            migrationBuilder.DropTable(
                name: "purchase_order_line_balances",
                schema: "procurement");

            migrationBuilder.DropCheckConstraint(
                name: "ck_purchase_orders_status",
                schema: "procurement",
                table: "purchase_orders");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchase_orders_status",
                schema: "procurement",
                table: "purchase_orders",
                sql: "status IN ('draft', 'pending_approval', 'approved', 'issued', 'cancelled', 'closed')");
        }
    }
}
