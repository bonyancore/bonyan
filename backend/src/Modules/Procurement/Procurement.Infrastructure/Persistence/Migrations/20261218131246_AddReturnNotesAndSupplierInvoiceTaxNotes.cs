using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReturnNotesAndSupplierInvoiceTaxNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_supplier_invoices_amounts",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.AddColumn<string>(
                name: "dispute_from_status",
                schema: "procurement",
                table: "supplier_invoices",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "dispute_resolution_note",
                schema: "procurement",
                table: "supplier_invoices",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "dispute_resolved_at",
                schema: "procurement",
                table: "supplier_invoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "dispute_resolved_by",
                schema: "procurement",
                table: "supplier_invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "document_type",
                schema: "procurement",
                table: "supplier_invoices",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "invoice");

            migrationBuilder.AddColumn<Guid>(
                name: "original_invoice_id",
                schema: "procurement",
                table: "supplier_invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "stamp_amount",
                schema: "procurement",
                table: "supplier_invoices",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "tax_code",
                schema: "procurement",
                table: "supplier_invoices",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "variance_acceptance_note",
                schema: "procurement",
                table: "supplier_invoices",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "variance_accepted_at",
                schema: "procurement",
                table: "supplier_invoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "variance_accepted_by",
                schema: "procurement",
                table: "supplier_invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "withholding_amount",
                schema: "procurement",
                table: "supplier_invoices",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "withholding_rate_pct",
                schema: "procurement",
                table: "supplier_invoices",
                type: "numeric(7,4)",
                precision: 7,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "return_notes",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    return_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    goods_receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    return_date = table.Column<DateOnly>(type: "date", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    total_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    posted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_by = table.Column<Guid>(type: "uuid", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_return_notes", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("ak_return_notes_tenant_number", x => new { x.tenant_id, x.return_number });
                    table.CheckConstraint("ck_return_notes_amount", "total_amount >= 0");
                    table.CheckConstraint("ck_return_notes_status", "status IN ('draft', 'posted', 'cancelled')");
                    table.ForeignKey(
                        name: "fk_return_notes_goods_receipts_tenant_id_goods_receipt_id",
                        columns: x => new { x.tenant_id, x.goods_receipt_id },
                        principalSchema: "procurement",
                        principalTable: "goods_receipts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "return_note_lines",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    return_note_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    goods_receipt_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_line_no = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    line_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_return_note_lines", x => new { x.tenant_id, x.return_note_id, x.id });
                    table.CheckConstraint("ck_return_note_lines_values", "line_no > 0 AND quantity > 0 AND unit_price >= 0 AND line_amount >= 0");
                    table.ForeignKey(
                        name: "fk_return_note_lines_goods_receipt_lines_tenant_id_goods_recei",
                        columns: x => new { x.tenant_id, x.goods_receipt_line_id },
                        principalSchema: "procurement",
                        principalTable: "goods_receipt_lines",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_return_note_lines_return_notes_tenant_id_return_note_id",
                        columns: x => new { x.tenant_id, x.return_note_id },
                        principalSchema: "procurement",
                        principalTable: "return_notes",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_invoices_tenant_original",
                schema: "procurement",
                table: "supplier_invoices",
                columns: new[] { "tenant_id", "original_invoice_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_supplier_invoices_amounts",
                schema: "procurement",
                table: "supplier_invoices",
                sql: "subtotal_amount >= 0 AND tax_amount >= 0 AND printed_gross_amount >= 0 AND deduction_amount >= 0 AND withholding_rate_pct BETWEEN 0 AND 100 AND withholding_amount >= 0 AND stamp_amount >= 0 AND total_amount >= 0 AND amount_paid >= 0 AND amount_paid <= total_amount");

            migrationBuilder.AddCheckConstraint(
                name: "ck_supplier_invoices_document_type",
                schema: "procurement",
                table: "supplier_invoices",
                sql: "document_type IN ('invoice', 'credit_note', 'debit_note')");

            migrationBuilder.CreateIndex(
                name: "ix_return_note_lines_tenant_id_goods_receipt_line_id",
                schema: "procurement",
                table: "return_note_lines",
                columns: new[] { "tenant_id", "goods_receipt_line_id" });

            migrationBuilder.CreateIndex(
                name: "ux_return_note_lines_tenant_note_line_no",
                schema: "procurement",
                table: "return_note_lines",
                columns: new[] { "tenant_id", "return_note_id", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_return_notes_tenant_project_status_date",
                schema: "procurement",
                table: "return_notes",
                columns: new[] { "tenant_id", "project_id", "status", "return_date" });

            migrationBuilder.CreateIndex(
                name: "ix_return_notes_tenant_receipt",
                schema: "procurement",
                table: "return_notes",
                columns: new[] { "tenant_id", "goods_receipt_id" });

            migrationBuilder.EnableTenantRowLevelSecurity("procurement", "return_notes");
            migrationBuilder.EnableTenantRowLevelSecurity("procurement", "return_note_lines");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("procurement", "return_note_lines");
            migrationBuilder.DisableTenantRowLevelSecurity("procurement", "return_notes");

            migrationBuilder.DropTable(
                name: "return_note_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "return_notes",
                schema: "procurement");

            migrationBuilder.DropIndex(
                name: "ix_supplier_invoices_tenant_original",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropCheckConstraint(
                name: "ck_supplier_invoices_amounts",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropCheckConstraint(
                name: "ck_supplier_invoices_document_type",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropColumn(
                name: "dispute_from_status",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropColumn(
                name: "dispute_resolution_note",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropColumn(
                name: "dispute_resolved_at",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropColumn(
                name: "dispute_resolved_by",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropColumn(
                name: "document_type",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropColumn(
                name: "original_invoice_id",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropColumn(
                name: "stamp_amount",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropColumn(
                name: "tax_code",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropColumn(
                name: "variance_acceptance_note",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropColumn(
                name: "variance_accepted_at",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropColumn(
                name: "variance_accepted_by",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropColumn(
                name: "withholding_amount",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.DropColumn(
                name: "withholding_rate_pct",
                schema: "procurement",
                table: "supplier_invoices");

            migrationBuilder.AddCheckConstraint(
                name: "ck_supplier_invoices_amounts",
                schema: "procurement",
                table: "supplier_invoices",
                sql: "subtotal_amount >= 0 AND tax_amount >= 0 AND printed_gross_amount >= 0 AND deduction_amount >= 0 AND total_amount >= 0 AND amount_paid >= 0 AND amount_paid <= total_amount");
        }
    }
}
