using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Planning.Infrastructure.Persistence.Migrations;

/// <summary>
/// Makes the site-request line unit price optional. A requester without
/// procurement.price.view cannot see or enter prices, so the line is recorded
/// unpriced and Procurement sources it during the purchase-request flow.
/// </summary>
[DbContext(typeof(PlanningDbContext))]
[Migration("20261211120000_MakeSiteRequestPriceOptional")]
public sealed class MakeSiteRequestPriceOptional : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_site_request_line_quantity",
            table: "site_request_lines",
            schema: PlanningDbContext.Schema);

        migrationBuilder.AlterColumn<decimal>(
            name: "estimated_unit_price",
            table: "site_request_lines",
            type: "numeric(18,4)",
            nullable: true,
            schema: PlanningDbContext.Schema,
            oldClrType: typeof(decimal),
            oldType: "numeric(18,4)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_site_request_line_quantity",
            table: "site_request_lines",
            schema: PlanningDbContext.Schema,
            sql: "quantity >= 0 AND (estimated_unit_price IS NULL OR estimated_unit_price > 0)");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_site_request_line_quantity",
            table: "site_request_lines",
            schema: PlanningDbContext.Schema);

        // Rows recorded without a price cannot satisfy the old constraint; give them
        // a nominal value so the rollback can complete.
        migrationBuilder.Sql(
            $"UPDATE {PlanningDbContext.Schema}.site_request_lines SET estimated_unit_price = 0.0001 WHERE estimated_unit_price IS NULL;");

        migrationBuilder.AlterColumn<decimal>(
            name: "estimated_unit_price",
            table: "site_request_lines",
            type: "numeric(18,4)",
            nullable: false,
            schema: PlanningDbContext.Schema,
            oldClrType: typeof(decimal),
            oldType: "numeric(18,4)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_site_request_line_quantity",
            table: "site_request_lines",
            schema: PlanningDbContext.Schema,
            sql: "quantity >= 0 AND estimated_unit_price > 0");
    }
}
