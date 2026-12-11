using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGoodsReceiptsAndInvoices : Migration
    {
        private static readonly string[] TenantTables =
        [
            "goods_receipts",
            "goods_receipt_lines",
            "goods_receipt_attachments",
            "supplier_invoices",
            "supplier_invoice_lines"
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "goods_receipts",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grn_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    client_ref = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    receipt_date = table.Column<DateOnly>(type: "date", nullable: false),
                    delivery_note_no = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    vehicle_ref = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    received_by = table.Column<Guid>(type: "uuid", nullable: false),
                    site_zone_id = table.Column<Guid>(type: "uuid", nullable: true),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    posted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reversed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reversed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reversal_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    over_tolerance_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    device_captured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goods_receipts", x => x.id);
                    table.UniqueConstraint("ak_goods_receipts_tenant_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_goods_receipts_dates", "receipt_date <= CURRENT_DATE");
                    table.CheckConstraint("ck_goods_receipts_status", "status IN ('draft', 'posted', 'cancelled', 'reversed')");
                    table.ForeignKey(
                        name: "fk_goods_receipts_purchase_order_versions_tenant_id_purchase_o",
                        columns: x => new { x.tenant_id, x.purchase_order_version_id },
                        principalSchema: "procurement",
                        principalTable: "purchase_order_versions",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_goods_receipts_purchase_orders_tenant_id_purchase_order_id",
                        columns: x => new { x.tenant_id, x.purchase_order_id },
                        principalSchema: "procurement",
                        principalTable: "purchase_orders",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_invoices",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    supplier_invoice_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    supplier_invoice_number_normalized = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    invoice_date = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    subtotal_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    deduction_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    amount_paid = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    approval_instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    submitted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    dispute_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_invoices", x => x.id);
                    table.UniqueConstraint("ak_supplier_invoices_tenant_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_supplier_invoices_amounts", "subtotal_amount >= 0 AND tax_amount >= 0 AND deduction_amount >= 0 AND total_amount >= 0 AND amount_paid >= 0 AND amount_paid <= total_amount");
                    table.CheckConstraint("ck_supplier_invoices_dates", "due_date >= invoice_date");
                    table.CheckConstraint("ck_supplier_invoices_status", "status IN ('draft', 'matched', 'requires_review', 'disputed', 'pending_approval', 'approved', 'posted', 'cancelled', 'reversed')");
                    table.ForeignKey(
                        name: "fk_supplier_invoices_purchase_order_versions_tenant_id_purchas",
                        columns: x => new { x.tenant_id, x.purchase_order_version_id },
                        principalSchema: "procurement",
                        principalTable: "purchase_order_versions",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_invoices_purchase_orders_tenant_id_purchase_order_",
                        columns: x => new { x.tenant_id, x.purchase_order_id },
                        principalSchema: "procurement",
                        principalTable: "purchase_orders",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "goods_receipt_lines",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    goods_receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    purchase_order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_line_no = table.Column<int>(type: "integer", nullable: false),
                    delivered_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    accepted_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    rejected_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    original_unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    conversion_factor = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    condition = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    rejection_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    tolerance_decision = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    accepted_unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    accepted_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    batch_ref = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    expiry_date = table.Column<DateOnly>(type: "date", nullable: true),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goods_receipt_lines", x => new { x.tenant_id, x.goods_receipt_id, x.id });
                    table.UniqueConstraint("ak_goods_receipt_lines_tenant_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_goods_receipt_lines_amounts", "accepted_unit_price IS NULL OR accepted_unit_price >= 0");
                    table.CheckConstraint("ck_goods_receipt_lines_quantities", "line_no > 0 AND delivered_qty > 0 AND accepted_qty >= 0 AND rejected_qty >= 0 AND accepted_qty + rejected_qty = delivered_qty AND conversion_factor > 0");
                    table.CheckConstraint("ck_goods_receipt_lines_tolerance_decision", "tolerance_decision IN ('within', 'over_accepted_with_permission', 'under_noted')");
                    table.ForeignKey(
                        name: "fk_goods_receipt_lines_goods_receipts_tenant_id_goods_receipt_",
                        columns: x => new { x.tenant_id, x.goods_receipt_id },
                        principalSchema: "procurement",
                        principalTable: "goods_receipts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_goods_receipt_lines_purchase_order_lines_tenant_id_purchase",
                        columns: x => new { x.tenant_id, x.purchase_order_line_id },
                        principalSchema: "procurement",
                        principalTable: "purchase_order_lines",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_invoice_lines",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    purchase_order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_line_no = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    original_unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    conversion_factor = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    tax_rate_pct = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    line_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    match_result = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    matchable_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    quantity_variance = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    price_variance_pct = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: true),
                    amount_variance = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    accrued_amount_matched = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_invoice_lines", x => new { x.tenant_id, x.supplier_invoice_id, x.id });
                    table.UniqueConstraint("ak_supplier_invoice_lines_tenant_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_supplier_invoice_lines_match_result", "match_result IN ('matched', 'within_tolerance', 'qty_over_received', 'qty_over_ordered', 'no_receipt', 'receipt_not_accepted', 'price_variance', 'unordered_item')");
                    table.CheckConstraint("ck_supplier_invoice_lines_values", "line_no > 0 AND quantity > 0 AND conversion_factor > 0 AND unit_price >= 0 AND tax_rate_pct BETWEEN 0 AND 100 AND line_amount >= 0 AND tax_amount >= 0 AND matchable_quantity >= 0 AND accrued_amount_matched >= 0");
                    table.ForeignKey(
                        name: "fk_supplier_invoice_lines_purchase_order_lines_tenant_id_purch",
                        columns: x => new { x.tenant_id, x.purchase_order_line_id },
                        principalSchema: "procurement",
                        principalTable: "purchase_order_lines",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_invoice_lines_supplier_invoices_tenant_id_supplier",
                        columns: x => new { x.tenant_id, x.supplier_invoice_id },
                        principalSchema: "procurement",
                        principalTable: "supplier_invoices",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "goods_receipt_attachments",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    goods_receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    goods_receipt_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    taken_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    gps_json = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goods_receipt_attachments", x => x.id);
                    table.UniqueConstraint("ak_goods_receipt_attachments_tenant_id", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_goods_receipt_attachments_goods_receipt_lines_tenant_id_goo",
                        columns: x => new { x.tenant_id, x.goods_receipt_line_id },
                        principalSchema: "procurement",
                        principalTable: "goods_receipt_lines",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_goods_receipt_attachments_goods_receipts_tenant_id_goods_re",
                        columns: x => new { x.tenant_id, x.goods_receipt_id },
                        principalSchema: "procurement",
                        principalTable: "goods_receipts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipt_attachments_tenant_id_goods_receipt_line_id",
                schema: "procurement",
                table: "goods_receipt_attachments",
                columns: new[] { "tenant_id", "goods_receipt_line_id" });

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipt_attachments_tenant_receipt_kind",
                schema: "procurement",
                table: "goods_receipt_attachments",
                columns: new[] { "tenant_id", "goods_receipt_id", "kind" });

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipt_lines_tenant_po_line",
                schema: "procurement",
                table: "goods_receipt_lines",
                columns: new[] { "tenant_id", "purchase_order_line_id" });

            migrationBuilder.CreateIndex(
                name: "ux_goods_receipt_lines_tenant_receipt_line_no",
                schema: "procurement",
                table: "goods_receipt_lines",
                columns: new[] { "tenant_id", "goods_receipt_id", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipts_tenant_id_purchase_order_version_id",
                schema: "procurement",
                table: "goods_receipts",
                columns: new[] { "tenant_id", "purchase_order_version_id" });

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipts_tenant_po_status",
                schema: "procurement",
                table: "goods_receipts",
                columns: new[] { "tenant_id", "purchase_order_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipts_tenant_project_date",
                schema: "procurement",
                table: "goods_receipts",
                columns: new[] { "tenant_id", "project_id", "receipt_date" });

            migrationBuilder.CreateIndex(
                name: "ux_goods_receipts_tenant_client_ref",
                schema: "procurement",
                table: "goods_receipts",
                columns: new[] { "tenant_id", "client_ref" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_goods_receipts_tenant_number",
                schema: "procurement",
                table: "goods_receipts",
                columns: new[] { "tenant_id", "grn_number" },
                unique: true,
                filter: "grn_number IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_goods_receipts_tenant_supplier_delivery_note_posted",
                schema: "procurement",
                table: "goods_receipts",
                columns: new[] { "tenant_id", "supplier_id", "delivery_note_no" },
                unique: true,
                filter: "status = 'posted' AND delivery_note_no IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_invoice_lines_tenant_id_purchase_order_line_id",
                schema: "procurement",
                table: "supplier_invoice_lines",
                columns: new[] { "tenant_id", "purchase_order_line_id" });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_invoice_lines_tenant_invoice_line_no",
                schema: "procurement",
                table: "supplier_invoice_lines",
                columns: new[] { "tenant_id", "supplier_invoice_id", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_supplier_invoices_tenant_id_purchase_order_id",
                schema: "procurement",
                table: "supplier_invoices",
                columns: new[] { "tenant_id", "purchase_order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_invoices_tenant_id_purchase_order_version_id",
                schema: "procurement",
                table: "supplier_invoices",
                columns: new[] { "tenant_id", "purchase_order_version_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_invoices_tenant_project_status_date",
                schema: "procurement",
                table: "supplier_invoices",
                columns: new[] { "tenant_id", "project_id", "status", "invoice_date" });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_invoices_tenant_number",
                schema: "procurement",
                table: "supplier_invoices",
                columns: new[] { "tenant_id", "invoice_number" },
                unique: true,
                filter: "invoice_number IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_supplier_invoices_tenant_supplier_number",
                schema: "procurement",
                table: "supplier_invoices",
                columns: new[] { "tenant_id", "supplier_id", "supplier_invoice_number_normalized" },
                unique: true);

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
                name: "goods_receipt_attachments",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "supplier_invoice_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "goods_receipt_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "supplier_invoices",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "goods_receipts",
                schema: "procurement");
        }
    }
}
