using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ProcurementDbContext))]
[Migration("20261212093000_AddSupplierInvoiceRegisteredAt")]
public partial class AddSupplierInvoiceRegisteredAt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "registered_at",
            schema: "procurement",
            table: "supplier_invoices",
            type: "timestamp with time zone",
            nullable: true);

        // Older rows do not record the registration instant. created_at is the best available
        // stable fallback; all newly registered invoices get the exact registration time.
        migrationBuilder.Sql("UPDATE procurement.supplier_invoices SET registered_at = created_at WHERE invoice_number IS NOT NULL;");

    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "registered_at",
            schema: "procurement",
            table: "supplier_invoices");
    }
}
