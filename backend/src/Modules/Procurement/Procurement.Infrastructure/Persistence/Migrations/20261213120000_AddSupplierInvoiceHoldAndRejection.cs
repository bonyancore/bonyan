using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ProcurementDbContext))]
[Migration("20261213120000_AddSupplierInvoiceHoldAndRejection")]
public partial class AddSupplierInvoiceHoldAndRejection : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "hold_reason",
            schema: "procurement",
            table: "supplier_invoices",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.DropCheckConstraint(
            name: "ck_supplier_invoices_status",
            schema: "procurement",
            table: "supplier_invoices");

        migrationBuilder.AddCheckConstraint(
            name: "ck_supplier_invoices_status",
            schema: "procurement",
            table: "supplier_invoices",
            sql: "status IN ('draft', 'matched', 'requires_review', 'disputed', 'pending_approval', 'approved', 'posted', 'on_hold', 'rejected', 'cancelled', 'reversed')");

        migrationBuilder.DropIndex(
            name: "ux_supplier_invoices_tenant_supplier_number",
            schema: "procurement",
            table: "supplier_invoices");

        migrationBuilder.CreateIndex(
            name: "ux_supplier_invoices_tenant_supplier_number",
            schema: "procurement",
            table: "supplier_invoices",
            columns: new[] { "tenant_id", "supplier_id", "supplier_invoice_number_normalized" },
            unique: true,
            filter: "status NOT IN ('rejected', 'cancelled')");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ux_supplier_invoices_tenant_supplier_number",
            schema: "procurement",
            table: "supplier_invoices");

        migrationBuilder.CreateIndex(
            name: "ux_supplier_invoices_tenant_supplier_number",
            schema: "procurement",
            table: "supplier_invoices",
            columns: new[] { "tenant_id", "supplier_id", "supplier_invoice_number_normalized" },
            unique: true);

        migrationBuilder.DropCheckConstraint(
            name: "ck_supplier_invoices_status",
            schema: "procurement",
            table: "supplier_invoices");

        migrationBuilder.AddCheckConstraint(
            name: "ck_supplier_invoices_status",
            schema: "procurement",
            table: "supplier_invoices",
            sql: "status IN ('draft', 'matched', 'requires_review', 'disputed', 'pending_approval', 'approved', 'posted', 'cancelled', 'reversed')");

        migrationBuilder.DropColumn(
            name: "hold_reason",
            schema: "procurement",
            table: "supplier_invoices");
    }
}
