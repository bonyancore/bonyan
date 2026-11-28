using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ProcurementDbContext))]
[Migration("20261129120000_PurchaseRequestStateMachine")]
public partial class PurchaseRequestStateMachine : Migration
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        ProcurementDbContextModelSnapshot.ApplyTo(modelBuilder);

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_purchase_requests_status",
            schema: "procurement",
            table: "purchase_requests");
        migrationBuilder.AddCheckConstraint(
            name: "ck_purchase_requests_status",
            schema: "procurement",
            table: "purchase_requests",
            sql: "status in ('draft', 'submitted', 'approved', 'partly_ordered', 'ordered', 'partly_delivered', 'delivered', 'closed', 'rejected', 'cancelled')");
        migrationBuilder.AlterColumn<string>(
            name: "status",
            schema: "procurement",
            table: "purchase_requests",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20);

        migrationBuilder.AddColumn<string>(
            name: "cancellation_reason",
            schema: "procurement",
            table: "purchase_requests",
            type: "character varying(1000)",
            maxLength: 1000,
            nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "origin",
            schema: "procurement",
            table: "purchase_requests",
            type: "character varying(24)",
            maxLength: 24,
            nullable: false,
            defaultValue: "manual");
        migrationBuilder.AddColumn<bool>(
            name: "duplicate_flag",
            schema: "procurement",
            table: "purchase_requests",
            type: "boolean",
            nullable: false,
            defaultValue: false);
        migrationBuilder.AddColumn<DateTime>(
            name: "submitted_at",
            schema: "procurement",
            table: "purchase_requests",
            type: "timestamp with time zone",
            nullable: true);
        migrationBuilder.AddColumn<DateTime>(
            name: "approved_at",
            schema: "procurement",
            table: "purchase_requests",
            type: "timestamp with time zone",
            nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "approved_by",
            schema: "procurement",
            table: "purchase_requests",
            type: "uuid",
            nullable: true);

        migrationBuilder.DropCheckConstraint(
            name: "ck_purchase_request_items_quantity_amount",
            schema: "procurement",
            table: "purchase_request_items");
        migrationBuilder.DropCheckConstraint(
            name: "ck_purchase_request_items_quantity_unit",
            schema: "procurement",
            table: "purchase_request_items");
        migrationBuilder.AddCheckConstraint(
            name: "ck_purchase_request_items_quantity_amount",
            schema: "procurement",
            table: "purchase_request_items",
            sql: "quantity_amount > 0");
        migrationBuilder.AddCheckConstraint(
            name: "ck_purchase_request_items_quantity_unit",
            schema: "procurement",
            table: "purchase_request_items",
            sql: "length(trim(quantity_unit)) between 1 and 20");
        migrationBuilder.AddCheckConstraint(
            name: "ck_purchase_request_items_ordered_quantity",
            schema: "procurement",
            table: "purchase_request_items",
            sql: "ordered_quantity >= 0 and (ordered_quantity <= quantity_amount or over_order_reason is not null)");
        migrationBuilder.AddCheckConstraint(
            name: "ck_purchase_request_items_delivered_quantity",
            schema: "procurement",
            table: "purchase_request_items",
            sql: "delivered_quantity >= 0 and (delivered_quantity <= ordered_quantity or over_delivery_reason is not null)");
        migrationBuilder.AddCheckConstraint(
            name: "ck_purchase_request_items_status",
            schema: "procurement",
            table: "purchase_request_items",
            sql: "status in ('open', 'in_sourcing', 'awaiting_review', 'po_draft', 'ordered', 'partly_delivered', 'delivered', 'closed', 'cancelled')");
        migrationBuilder.AddCheckConstraint(
            name: "ck_purchase_request_items_route",
            schema: "procurement",
            table: "purchase_request_items",
            sql: "route is null or route in ('auto_sourcing', 'manual_rfq', 'direct_po', 'framework_call_off')");

        migrationBuilder.AddColumn<Guid>(
            name: "material_id",
            schema: "procurement",
            table: "purchase_request_items",
            type: "uuid",
            nullable: true);
        migrationBuilder.AddColumn<bool>(
            name: "material_auto_sourcing_enabled",
            schema: "procurement",
            table: "purchase_request_items",
            type: "boolean",
            nullable: false,
            defaultValue: false);
        migrationBuilder.AddColumn<string>(
            name: "route",
            schema: "procurement",
            table: "purchase_request_items",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "status",
            schema: "procurement",
            table: "purchase_request_items",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "open");
        migrationBuilder.AddColumn<string>(
            name: "budget_check_result",
            schema: "procurement",
            table: "purchase_request_items",
            type: "character varying(24)",
            maxLength: 24,
            nullable: false,
            defaultValue: "not_checked");
        migrationBuilder.AddColumn<string>(
            name: "budget_reason",
            schema: "procurement",
            table: "purchase_request_items",
            type: "character varying(1000)",
            maxLength: 1000,
            nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "duplicate_of_line_id",
            schema: "procurement",
            table: "purchase_request_items",
            type: "uuid",
            nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "duplicate_clear_note",
            schema: "procurement",
            table: "purchase_request_items",
            type: "character varying(1000)",
            maxLength: 1000,
            nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "route_change_reason",
            schema: "procurement",
            table: "purchase_request_items",
            type: "character varying(1000)",
            maxLength: 1000,
            nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "over_order_reason",
            schema: "procurement",
            table: "purchase_request_items",
            type: "character varying(1000)",
            maxLength: 1000,
            nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "over_delivery_reason",
            schema: "procurement",
            table: "purchase_request_items",
            type: "character varying(1000)",
            maxLength: 1000,
            nullable: true);
        migrationBuilder.AddColumn<decimal>(
            name: "ordered_quantity",
            schema: "procurement",
            table: "purchase_request_items",
            type: "numeric(18,4)",
            nullable: false,
            defaultValue: 0m);
        migrationBuilder.AddColumn<decimal>(
            name: "delivered_quantity",
            schema: "procurement",
            table: "purchase_request_items",
            type: "numeric(18,4)",
            nullable: false,
            defaultValue: 0m);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("ck_purchase_requests_status", "purchase_requests", "procurement");
        migrationBuilder.AddCheckConstraint(
            "ck_purchase_requests_status",
            "purchase_requests",
            "status in ('draft', 'submitted', 'approved', 'rejected', 'cancelled')",
            "procurement");
        migrationBuilder.AlterColumn<string>(
            name: "status",
            schema: "procurement",
            table: "purchase_requests",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(32)",
            oldMaxLength: 32);

        migrationBuilder.DropCheckConstraint("ck_purchase_request_items_route", "purchase_request_items", "procurement");
        migrationBuilder.DropCheckConstraint("ck_purchase_request_items_status", "purchase_request_items", "procurement");
        migrationBuilder.DropCheckConstraint("ck_purchase_request_items_delivered_quantity", "purchase_request_items", "procurement");
        migrationBuilder.DropCheckConstraint("ck_purchase_request_items_ordered_quantity", "purchase_request_items", "procurement");
        migrationBuilder.DropColumn("cancellation_reason", "purchase_requests", "procurement");
        migrationBuilder.DropColumn("origin", "purchase_requests", "procurement");
        migrationBuilder.DropColumn("duplicate_flag", "purchase_requests", "procurement");
        migrationBuilder.DropColumn("submitted_at", "purchase_requests", "procurement");
        migrationBuilder.DropColumn("approved_at", "purchase_requests", "procurement");
        migrationBuilder.DropColumn("approved_by", "purchase_requests", "procurement");
        migrationBuilder.DropColumn("material_id", "purchase_request_items", "procurement");
        migrationBuilder.DropColumn("material_auto_sourcing_enabled", "purchase_request_items", "procurement");
        migrationBuilder.DropColumn("route", "purchase_request_items", "procurement");
        migrationBuilder.DropColumn("status", "purchase_request_items", "procurement");
        migrationBuilder.DropColumn("budget_check_result", "purchase_request_items", "procurement");
        migrationBuilder.DropColumn("budget_reason", "purchase_request_items", "procurement");
        migrationBuilder.DropColumn("duplicate_of_line_id", "purchase_request_items", "procurement");
        migrationBuilder.DropColumn("duplicate_clear_note", "purchase_request_items", "procurement");
        migrationBuilder.DropColumn("route_change_reason", "purchase_request_items", "procurement");
        migrationBuilder.DropColumn("over_order_reason", "purchase_request_items", "procurement");
        migrationBuilder.DropColumn("over_delivery_reason", "purchase_request_items", "procurement");
        migrationBuilder.DropColumn("ordered_quantity", "purchase_request_items", "procurement");
        migrationBuilder.DropColumn("delivered_quantity", "purchase_request_items", "procurement");
    }
}
