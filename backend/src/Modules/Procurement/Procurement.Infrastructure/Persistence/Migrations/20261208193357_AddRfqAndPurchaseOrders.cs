using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRfqAndPurchaseOrders : Migration
    {
        private static readonly string[] TenantTables =
        [
            "budget_lines",
            "purchase_orders",
            "purchase_order_versions",
            "purchase_order_lines",
            "purchase_order_delivery_slots",
            "rfqs",
            "rfq_lines",
            "rfq_invitations",
            "quotes",
            "quote_lines",
            "rfq_comparison_snapshots",
            "rfq_comparison_snapshot_lines"
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "budget_lines",
                schema: "procurement",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cost_code_id = table.Column<Guid>(type: "uuid", nullable: false),
                    budget_id = table.Column<Guid>(type: "uuid", nullable: false),
                    budget_version = table.Column<int>(type: "integer", nullable: false),
                    budget_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    budget_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_budget_lines", x => new { x.tenant_id, x.project_id, x.work_package_id, x.cost_code_id });
                    table.CheckConstraint("ck_procurement_budget_lines_amount", "budget_amount >= 0");
                    table.CheckConstraint("ck_procurement_budget_lines_quantity", "budget_quantity IS NULL OR budget_quantity >= 0");
                    table.CheckConstraint("ck_procurement_budget_lines_version", "budget_version > 0");
                });

            migrationBuilder.CreateTable(
                name: "purchase_orders",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    po_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    origin = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    source_purchase_request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_rfq_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_quote_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    current_version_no = table.Column<int>(type: "integer", nullable: false),
                    pending_version_no = table.Column<int>(type: "integer", nullable: true),
                    approval_instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    submitted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    issued_by = table.Column<Guid>(type: "uuid", nullable: true),
                    cancel_reason = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_orders", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("ak_purchase_orders_tenant_po_number", x => new { x.tenant_id, x.po_number });
                    table.CheckConstraint("ck_purchase_orders_origin", "origin IN ('manual', 'purchase_request', 'rfq_award')");
                    table.CheckConstraint("ck_purchase_orders_status", "status IN ('draft', 'pending_approval', 'approved', 'issued', 'cancelled', 'closed')");
                });

            migrationBuilder.CreateTable(
                name: "rfqs",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rfq_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    deadline_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    need_by_date = table.Column<DateOnly>(type: "date", nullable: true),
                    instructions = table.Column<string>(type: "text", nullable: true),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sent_by = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    awarded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    awarded_by = table.Column<Guid>(type: "uuid", nullable: true),
                    award_reason = table.Column<string>(type: "text", nullable: true),
                    award_override_reason = table.Column<string>(type: "text", nullable: true),
                    cancel_reason = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rfqs", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("ak_rfqs_tenant_rfq_number", x => new { x.tenant_id, x.rfq_number });
                    table.CheckConstraint("ck_rfqs_status", "status IN ('draft', 'sent', 'closed', 'awarded', 'cancelled')");
                    table.CheckConstraint("ck_rfqs_title", "length(trim(title)) > 0");
                });

            migrationBuilder.CreateTable(
                name: "purchase_order_versions",
                schema: "procurement",
                columns: table => new
                {
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_no = table.Column<int>(type: "integer", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    order_date = table.Column<DateOnly>(type: "date", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    payment_terms_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    credit_days = table.Column<int>(type: "integer", nullable: false),
                    fx_rate = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    header_discount_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    transport_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    transport_vat_rate_pct = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    subtotal_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    vat_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    base_total_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    budget_decision = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    budget_reason = table.Column<string>(type: "text", nullable: true),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    change_reason = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_order_versions", x => new { x.tenant_id, x.purchase_order_id, x.version_no });
                    table.UniqueConstraint("ak_purchase_order_versions_tenant_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_purchase_order_versions_amounts", "fx_rate > 0 AND header_discount_amount >= 0 AND transport_amount >= 0 AND transport_vat_rate_pct BETWEEN 0 AND 100 AND subtotal_amount >= 0 AND vat_amount >= 0 AND total_amount >= 0 AND base_total_amount >= 0");
                    table.CheckConstraint("ck_purchase_order_versions_number", "version_no > 0 AND credit_days >= 0");
                    table.CheckConstraint("ck_purchase_order_versions_status", "status IN ('draft', 'pending_approval', 'approved', 'issued', 'superseded', 'cancelled')");
                    table.ForeignKey(
                        name: "fk_purchase_order_versions_purchase_orders_tenant_id_purchase_",
                        columns: x => new { x.tenant_id, x.purchase_order_id },
                        principalSchema: "procurement",
                        principalTable: "purchase_orders",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "quotes",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rfq_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    supplier_quote_reference = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    revision_no = table.Column<int>(type: "integer", nullable: false),
                    supersedes_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_current = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    channel = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    fx_rate = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    received_on = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: true),
                    credit_days = table.Column<int>(type: "integer", nullable: false),
                    advance_pct = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    transport_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    other_charges_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    discount_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    minimum_order_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    vat_included = table.Column<bool>(type: "boolean", nullable: false),
                    is_late = table.Column<bool>(type: "boolean", nullable: false),
                    detail = table.Column<string>(type: "text", nullable: true),
                    file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rejection_reason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quotes", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_quotes_financial_values", "fx_rate > 0 AND credit_days >= 0 AND advance_pct BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_quotes_revision", "revision_no > 0");
                    table.CheckConstraint("ck_quotes_status", "status IN ('received', 'rejected', 'selected', 'superseded')");
                    table.ForeignKey(
                        name: "fk_quotes_quotes_tenant_id_supersedes_id",
                        columns: x => new { x.tenant_id, x.supersedes_id },
                        principalSchema: "procurement",
                        principalTable: "quotes",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quotes_rfqs_tenant_id_rfq_id",
                        columns: x => new { x.tenant_id, x.rfq_id },
                        principalSchema: "procurement",
                        principalTable: "rfqs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rfq_comparison_snapshots",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rfq_id = table.Column<Guid>(type: "uuid", nullable: false),
                    formula_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    financing_rate_monthly_pct = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    cost_weight = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    lead_time_weight = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    reliability_weight = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    frozen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rfq_comparison_snapshots", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("ak_rfq_comparison_snapshots_tenant_rfq", x => new { x.tenant_id, x.rfq_id });
                    table.CheckConstraint("ck_rfq_comparison_financing_rate", "financing_rate_monthly_pct >= 0");
                    table.CheckConstraint("ck_rfq_comparison_weights", "cost_weight >= 0 AND lead_time_weight >= 0 AND reliability_weight >= 0 AND cost_weight + lead_time_weight + reliability_weight = 100");
                    table.ForeignKey(
                        name: "fk_rfq_comparison_snapshots_rfqs_tenant_id_rfq_id",
                        columns: x => new { x.tenant_id, x.rfq_id },
                        principalSchema: "procurement",
                        principalTable: "rfqs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rfq_invitations",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    rfq_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    viewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    responded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rfq_invitations", x => new { x.tenant_id, x.rfq_id, x.id });
                    table.CheckConstraint("ck_rfq_invitations_status", "status IN ('invited', 'viewed', 'quoted', 'declined', 'no_response')");
                    table.ForeignKey(
                        name: "fk_rfq_invitations_rfqs_tenant_id_rfq_id",
                        columns: x => new { x.tenant_id, x.rfq_id },
                        principalSchema: "procurement",
                        principalTable: "rfqs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rfq_lines",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    rfq_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_request_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cost_code_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("ak_rfq_lines_tenant_id_rfq_id_id", x => new { x.tenant_id, x.rfq_id, x.id });
                    table.CheckConstraint("ck_rfq_lines_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_rfq_lines_rfqs_tenant_id_rfq_id",
                        columns: x => new { x.tenant_id, x.rfq_id },
                        principalSchema: "procurement",
                        principalTable: "rfqs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "purchase_order_lines",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    purchase_request_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quote_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    material_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    discount_pct = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    vat_rate_pct = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    line_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    line_vat_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    work_package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cost_code_id = table.Column<Guid>(type: "uuid", nullable: false),
                    needed_by_date = table.Column<DateOnly>(type: "date", nullable: false),
                    lead_time_days = table.Column<int>(type: "integer", nullable: false),
                    receipt_required = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_order_lines", x => new { x.tenant_id, x.purchase_order_version_id, x.id });
                    table.UniqueConstraint("ak_purchase_order_lines_tenant_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_purchase_order_lines_values", "line_no > 0 AND quantity > 0 AND unit_price >= 0 AND discount_pct BETWEEN 0 AND 100 AND vat_rate_pct BETWEEN 0 AND 100 AND lead_time_days >= 0");
                    table.ForeignKey(
                        name: "fk_purchase_order_lines_purchase_order_versions_tenant_id_purc",
                        columns: x => new { x.tenant_id, x.purchase_order_version_id },
                        principalSchema: "procurement",
                        principalTable: "purchase_order_versions",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rfq_comparison_snapshot_lines",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    row_no = table.Column<int>(type: "integer", nullable: false),
                    landed_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    credit_value_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    advance_cost_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    effective_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    lead_time_days = table.Column<int>(type: "integer", nullable: false),
                    reliability_score = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    cost_score = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: true),
                    lead_time_score = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: true),
                    total_score = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: true),
                    rank = table.Column<int>(type: "integer", nullable: true),
                    exclusion_reason = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                    price_above_recent = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rfq_comparison_snapshot_lines", x => new { x.tenant_id, x.snapshot_id, x.id });
                    table.CheckConstraint("ck_rfq_comparison_snapshot_lines_amounts", "landed_amount >= 0 AND credit_value_amount >= 0 AND advance_cost_amount >= 0 AND effective_amount >= 0");
                    table.CheckConstraint("ck_rfq_comparison_snapshot_lines_row", "row_no > 0");
                    table.ForeignKey(
                        name: "fk_rfq_comparison_snapshot_lines_rfq_comparison_snapshots_tena",
                        columns: x => new { x.tenant_id, x.snapshot_id },
                        principalSchema: "procurement",
                        principalTable: "rfq_comparison_snapshots",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "quote_lines",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rfq_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rfq_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    discount_pct = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    vat_rate_pct = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    spec_match = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    lead_time_days = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quote_lines", x => new { x.tenant_id, x.quote_id, x.id });
                    table.CheckConstraint("ck_quote_lines_spec_match", "spec_match IN ('match', 'partial', 'no_match')");
                    table.CheckConstraint("ck_quote_lines_values", "quantity > 0 AND unit_price >= 0 AND discount_pct BETWEEN 0 AND 100 AND vat_rate_pct BETWEEN 0 AND 100 AND lead_time_days >= 0");
                    table.ForeignKey(
                        name: "fk_quote_lines_quotes_tenant_id_quote_id",
                        columns: x => new { x.tenant_id, x.quote_id },
                        principalSchema: "procurement",
                        principalTable: "quotes",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_quote_lines_rfq_lines_tenant_id_rfq_id_rfq_line_id",
                        columns: x => new { x.tenant_id, x.rfq_id, x.rfq_line_id },
                        principalSchema: "procurement",
                        principalTable: "rfq_lines",
                        principalColumns: new[] { "tenant_id", "rfq_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_order_delivery_slots",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    planned_date = table.Column<DateOnly>(type: "date", nullable: false),
                    planned_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_order_delivery_slots", x => new { x.tenant_id, x.purchase_order_line_id, x.id });
                    table.CheckConstraint("ck_purchase_order_delivery_slots_values", "planned_quantity > 0");
                    table.ForeignKey(
                        name: "fk_purchase_order_delivery_slots_purchase_order_lines_tenant_i",
                        columns: x => new { x.tenant_id, x.purchase_order_line_id },
                        principalSchema: "procurement",
                        principalTable: "purchase_order_lines",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_procurement_budget_lines_tenant_budget_version",
                schema: "procurement",
                table: "budget_lines",
                columns: new[] { "tenant_id", "budget_id", "budget_version" });

            migrationBuilder.CreateIndex(
                name: "ux_purchase_order_lines_tenant_version_line_no",
                schema: "procurement",
                table: "purchase_order_lines",
                columns: new[] { "tenant_id", "purchase_order_version_id", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_tenant_project_status_created",
                schema: "procurement",
                table: "purchase_orders",
                columns: new[] { "tenant_id", "project_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_quote_lines_tenant_id_rfq_id_rfq_line_id",
                schema: "procurement",
                table: "quote_lines",
                columns: new[] { "tenant_id", "rfq_id", "rfq_line_id" });

            migrationBuilder.CreateIndex(
                name: "ux_quote_lines_rfq_line",
                schema: "procurement",
                table: "quote_lines",
                columns: new[] { "tenant_id", "quote_id", "rfq_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quotes_tenant_id_supersedes_id",
                schema: "procurement",
                table: "quotes",
                columns: new[] { "tenant_id", "supersedes_id" });

            migrationBuilder.CreateIndex(
                name: "ux_quotes_current_supplier_rfq",
                schema: "procurement",
                table: "quotes",
                columns: new[] { "tenant_id", "rfq_id", "supplier_id" },
                unique: true,
                filter: "is_current = true");

            migrationBuilder.CreateIndex(
                name: "ux_quotes_tenant_number",
                schema: "procurement",
                table: "quotes",
                columns: new[] { "tenant_id", "quote_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rfq_comparison_snapshot_lines_quote",
                schema: "procurement",
                table: "rfq_comparison_snapshot_lines",
                columns: new[] { "tenant_id", "snapshot_id", "quote_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rfq_comparison_snapshot_lines_rank",
                schema: "procurement",
                table: "rfq_comparison_snapshot_lines",
                columns: new[] { "tenant_id", "snapshot_id", "rank" },
                unique: true,
                filter: "rank IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_rfq_comparison_snapshots_tenant_rfq",
                schema: "procurement",
                table: "rfq_comparison_snapshots",
                columns: new[] { "tenant_id", "rfq_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rfq_invitations_supplier",
                schema: "procurement",
                table: "rfq_invitations",
                columns: new[] { "tenant_id", "rfq_id", "supplier_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rfq_lines_tenant_work_package_cost_code",
                schema: "procurement",
                table: "rfq_lines",
                columns: new[] { "tenant_id", "work_package_id", "cost_code_id" });

            migrationBuilder.CreateIndex(
                name: "ux_rfq_lines_request_line",
                schema: "procurement",
                table: "rfq_lines",
                columns: new[] { "tenant_id", "rfq_id", "purchase_request_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rfqs_tenant_project_status_deadline",
                schema: "procurement",
                table: "rfqs",
                columns: new[] { "tenant_id", "project_id", "status", "deadline_at" });

            foreach (var table in TenantTables)
            {
                migrationBuilder.EnableTenantRowLevelSecurity("procurement", table);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in TenantTables)
            {
                migrationBuilder.DisableTenantRowLevelSecurity("procurement", table);
            }

            migrationBuilder.DropTable(
                name: "budget_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "purchase_order_delivery_slots",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "quote_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "rfq_comparison_snapshot_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "rfq_invitations",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "purchase_order_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "quotes",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "rfq_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "rfq_comparison_snapshots",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "purchase_order_versions",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "rfqs",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "purchase_orders",
                schema: "procurement");
        }
    }
}
