using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialPurchaseRequestPersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "procurement");

            migrationBuilder.CreateTable(
                name: "purchase_requests",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    budget_result = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    approval_reason = table.Column<string>(type: "text", nullable: true),
                    rejection_reason = table.Column<string>(type: "text", nullable: true),
                    cancellation_reason = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_requests", x => x.id);
                    table.UniqueConstraint("ak_purchase_requests_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_purchase_requests_budget_result", "budget_result IS NULL OR budget_result IN ('within_budget', 'soft_overrun', 'hard_block')");
                    table.CheckConstraint("ck_purchase_requests_status", "status IN ('draft', 'submitted', 'rejected', 'approved', 'partly_ordered', 'ordered', 'partly_delivered', 'delivered', 'closed', 'cancelled')");
                });

            migrationBuilder.CreateTable(
                name: "purchase_request_lines",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    sourcing_route = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_duplicate = table.Column<bool>(type: "boolean", nullable: false),
                    duplicate_of_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    duplicate_review_note = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    ordered_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    ordered_unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    received_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    received_unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    requested_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    requested_unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_request_lines", x => new { x.tenant_id, x.purchase_request_id, x.id });
                    table.CheckConstraint("ck_purchase_request_lines_ordered_quantity", "ordered_quantity >= 0");
                    table.CheckConstraint("ck_purchase_request_lines_received_quantity", "received_quantity >= 0");
                    table.CheckConstraint("ck_purchase_request_lines_requested_quantity", "requested_quantity > 0");
                    table.CheckConstraint("ck_purchase_request_lines_sourcing_route", "sourcing_route IN ('auto_sourcing', 'manual_rfq', 'direct_po', 'framework_call_off')");
                    table.CheckConstraint("ck_purchase_request_lines_status", "status IN ('open', 'in_sourcing', 'awaiting_review', 'po_draft', 'ordered', 'partly_delivered', 'delivered', 'closed', 'cancelled')");
                    table.ForeignKey(
                        name: "fk_purchase_request_lines_purchase_request_lines_tenant_id_pur",
                        columns: x => new { x.tenant_id, x.purchase_request_id, x.duplicate_of_item_id },
                        principalSchema: "procurement",
                        principalTable: "purchase_request_lines",
                        principalColumns: new[] { "tenant_id", "purchase_request_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_request_lines_purchase_requests_tenant_id_purchase",
                        columns: x => new { x.tenant_id, x.purchase_request_id },
                        principalSchema: "procurement",
                        principalTable: "purchase_requests",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_request_lines_tenant_id_purchase_request_id_duplic",
                schema: "procurement",
                table: "purchase_request_lines",
                columns: new[] { "tenant_id", "purchase_request_id", "duplicate_of_item_id" });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_request_lines_tenant_material",
                schema: "procurement",
                table: "purchase_request_lines",
                columns: new[] { "tenant_id", "material_id" });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_request_lines_tenant_request_status",
                schema: "procurement",
                table: "purchase_request_lines",
                columns: new[] { "tenant_id", "purchase_request_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_requests_tenant_created_id",
                schema: "procurement",
                table: "purchase_requests",
                columns: new[] { "tenant_id", "created_at", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_requests_tenant_project_status",
                schema: "procurement",
                table: "purchase_requests",
                columns: new[] { "tenant_id", "project_id", "status" });

            migrationBuilder.EnableTenantRowLevelSecurity("procurement", "purchase_requests");
            migrationBuilder.EnableTenantRowLevelSecurity("procurement", "purchase_request_lines");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("procurement", "purchase_request_lines");
            migrationBuilder.DisableTenantRowLevelSecurity("procurement", "purchase_requests");

            migrationBuilder.DropTable(
                name: "purchase_request_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "purchase_requests",
                schema: "procurement");
        }
    }
}
