using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ProcurementDbContext))]
[Migration("20261201090000_AddManualPurchaseRequestFields")]
public partial class AddManualPurchaseRequestFields : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "pr_number", schema: "procurement", table: "purchase_requests",
            type: "character varying(50)", maxLength: 50, nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "requested_by", schema: "procurement", table: "purchase_requests",
            type: "uuid", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "currency", schema: "procurement", table: "purchase_requests",
            type: "character varying(3)", maxLength: 3, nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "priority", schema: "procurement", table: "purchase_requests",
            type: "character varying(20)", maxLength: 20, nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "notes", schema: "procurement", table: "purchase_requests",
            type: "text", nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "approval_instance_id", schema: "procurement", table: "purchase_requests",
            type: "uuid", nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "submitted_by", schema: "procurement", table: "purchase_requests",
            type: "uuid", nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "work_package_id", schema: "procurement", table: "purchase_request_lines",
            type: "uuid", nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "cost_code_id", schema: "procurement", table: "purchase_request_lines",
            type: "uuid", nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "zone_id", schema: "procurement", table: "purchase_request_lines",
            type: "uuid", nullable: true);
        migrationBuilder.AddColumn<DateOnly>(
            name: "needed_by_date", schema: "procurement", table: "purchase_request_lines",
            type: "date", nullable: true);
        migrationBuilder.AddColumn<decimal>(
            name: "estimated_unit_price", schema: "procurement", table: "purchase_request_lines",
            type: "numeric(18,4)", precision: 18, scale: 4, nullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "material_id", schema: "procurement", table: "purchase_request_lines",
            type: "uuid", nullable: true,
            oldClrType: typeof(Guid), oldType: "uuid");

        migrationBuilder.DropCheckConstraint(
            name: "ck_purchase_requests_budget_result",
            schema: "procurement", table: "purchase_requests");
        migrationBuilder.AddCheckConstraint(
            name: "ck_purchase_requests_budget_result",
            schema: "procurement", table: "purchase_requests",
            sql: "budget_result IS NULL OR budget_result IN ('within_budget', 'soft_overrun', 'hard_block', 'not_checked')");
        migrationBuilder.AddCheckConstraint(
            name: "ck_purchase_request_lines_estimated_unit_price",
            schema: "procurement", table: "purchase_request_lines",
            sql: "estimated_unit_price IS NULL OR estimated_unit_price > 0");
        migrationBuilder.CreateIndex(
            name: "ux_purchase_requests_tenant_pr_number",
            schema: "procurement", table: "purchase_requests",
            columns: new[] { "tenant_id", "pr_number" },
            unique: true,
            filter: "pr_number IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ux_purchase_requests_tenant_pr_number",
            schema: "procurement", table: "purchase_requests");
        migrationBuilder.DropCheckConstraint(
            name: "ck_purchase_request_lines_estimated_unit_price",
            schema: "procurement", table: "purchase_request_lines");
        migrationBuilder.DropCheckConstraint(
            name: "ck_purchase_requests_budget_result",
            schema: "procurement", table: "purchase_requests");
        migrationBuilder.AddCheckConstraint(
            name: "ck_purchase_requests_budget_result",
            schema: "procurement", table: "purchase_requests",
            sql: "budget_result IS NULL OR budget_result IN ('within_budget', 'soft_overrun', 'hard_block')");

        migrationBuilder.AlterColumn<Guid>(
            name: "material_id", schema: "procurement", table: "purchase_request_lines",
            type: "uuid", nullable: false,
            oldClrType: typeof(Guid), oldType: "uuid", oldNullable: true);
        migrationBuilder.DropColumn(name: "work_package_id", schema: "procurement", table: "purchase_request_lines");
        migrationBuilder.DropColumn(name: "cost_code_id", schema: "procurement", table: "purchase_request_lines");
        migrationBuilder.DropColumn(name: "zone_id", schema: "procurement", table: "purchase_request_lines");
        migrationBuilder.DropColumn(name: "needed_by_date", schema: "procurement", table: "purchase_request_lines");
        migrationBuilder.DropColumn(name: "estimated_unit_price", schema: "procurement", table: "purchase_request_lines");
        migrationBuilder.DropColumn(name: "pr_number", schema: "procurement", table: "purchase_requests");
        migrationBuilder.DropColumn(name: "requested_by", schema: "procurement", table: "purchase_requests");
        migrationBuilder.DropColumn(name: "currency", schema: "procurement", table: "purchase_requests");
        migrationBuilder.DropColumn(name: "priority", schema: "procurement", table: "purchase_requests");
        migrationBuilder.DropColumn(name: "notes", schema: "procurement", table: "purchase_requests");
        migrationBuilder.DropColumn(name: "approval_instance_id", schema: "procurement", table: "purchase_requests");
        migrationBuilder.DropColumn(name: "submitted_by", schema: "procurement", table: "purchase_requests");
    }
}
