using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations;

/// <summary>
/// PRC-407: stores the supplier acknowledgement timestamp and the short-close reason on a PO.
/// </summary>
[DbContext(typeof(ProcurementDbContext))]
[Migration("20261218120000_AddPurchaseOrderAcknowledgementAndShortClose")]
public partial class AddPurchaseOrderAcknowledgementAndShortClose : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "short_close_reason", schema: "procurement", table: "purchase_orders",
            type: "text", nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "acknowledged_at", schema: "procurement", table: "purchase_orders",
            type: "timestamp with time zone", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "acknowledged_at", schema: "procurement", table: "purchase_orders");
        migrationBuilder.DropColumn(name: "short_close_reason", schema: "procurement", table: "purchase_orders");
    }
}
