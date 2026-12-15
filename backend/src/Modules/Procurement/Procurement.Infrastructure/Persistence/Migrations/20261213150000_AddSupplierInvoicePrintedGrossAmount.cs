using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ProcurementDbContext))]
[Migration("20261213150000_AddSupplierInvoicePrintedGrossAmount")]
public partial class AddSupplierInvoicePrintedGrossAmount : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "printed_gross_amount",
            schema: "procurement",
            table: "supplier_invoices",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.Sql(
            "UPDATE procurement.supplier_invoices SET printed_gross_amount = subtotal_amount + tax_amount;");

        migrationBuilder.AlterColumn<decimal>(
            name: "printed_gross_amount",
            schema: "procurement",
            table: "supplier_invoices",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "numeric(18,4)",
            oldPrecision: 18,
            oldScale: 4,
            oldNullable: true);

        migrationBuilder.DropCheckConstraint(
            name: "ck_supplier_invoices_amounts",
            schema: "procurement",
            table: "supplier_invoices");

        migrationBuilder.AddCheckConstraint(
            name: "ck_supplier_invoices_amounts",
            schema: "procurement",
            table: "supplier_invoices",
            sql: "subtotal_amount >= 0 AND tax_amount >= 0 AND printed_gross_amount >= 0 AND deduction_amount >= 0 AND total_amount >= 0 AND amount_paid >= 0 AND amount_paid <= total_amount");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_supplier_invoices_amounts",
            schema: "procurement",
            table: "supplier_invoices");

        migrationBuilder.AddCheckConstraint(
            name: "ck_supplier_invoices_amounts",
            schema: "procurement",
            table: "supplier_invoices",
            sql: "subtotal_amount >= 0 AND tax_amount >= 0 AND deduction_amount >= 0 AND total_amount >= 0 AND amount_paid >= 0 AND amount_paid <= total_amount");

        migrationBuilder.DropColumn(
            name: "printed_gross_amount",
            schema: "procurement",
            table: "supplier_invoices");
    }
}
