using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ProcurementDbContext))]
[Migration("20261213130000_AddPurchaseOrderOtherCharges")]
public partial class AddPurchaseOrderOtherCharges : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "other_charges_amount",
            schema: "procurement",
            table: "purchase_order_versions",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.DropCheckConstraint(
            name: "ck_purchase_order_versions_amounts",
            schema: "procurement",
            table: "purchase_order_versions");

        migrationBuilder.AddCheckConstraint(
            name: "ck_purchase_order_versions_amounts",
            schema: "procurement",
            table: "purchase_order_versions",
            sql: "fx_rate > 0 AND header_discount_amount >= 0 AND transport_amount >= 0 AND other_charges_amount >= 0 AND transport_vat_rate_pct BETWEEN 0 AND 100 AND subtotal_amount >= 0 AND vat_amount >= 0 AND total_amount >= 0 AND base_total_amount >= 0");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_purchase_order_versions_amounts",
            schema: "procurement",
            table: "purchase_order_versions");

        migrationBuilder.AddCheckConstraint(
            name: "ck_purchase_order_versions_amounts",
            schema: "procurement",
            table: "purchase_order_versions",
            sql: "fx_rate > 0 AND header_discount_amount >= 0 AND transport_amount >= 0 AND transport_vat_rate_pct BETWEEN 0 AND 100 AND subtotal_amount >= 0 AND vat_amount >= 0 AND total_amount >= 0 AND base_total_amount >= 0");

        migrationBuilder.DropColumn(
            name: "other_charges_amount",
            schema: "procurement",
            table: "purchase_order_versions");
    }
}
