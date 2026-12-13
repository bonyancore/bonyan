using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentBatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "payment_batches",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    approval_instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    submitted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    released_by = table.Column<Guid>(type: "uuid", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payment_batches", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("ak_payment_batches_tenant_number", x => new { x.tenant_id, x.batch_number });
                    table.CheckConstraint("ck_payment_batches_status", "status IN ('draft', 'pending_approval', 'approved', 'released', 'partly_executed', 'executed', 'cancelled')");
                    table.CheckConstraint("ck_payment_batches_total", "total_amount >= 0");
                });

            migrationBuilder.CreateTable(
                name: "payments",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scheduled_date = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    method = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    bank_reference = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    executed_date = table.Column<DateOnly>(type: "date", nullable: true),
                    executed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    executed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    failure_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    reversal_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payments", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_payments_amount", "amount > 0");
                    table.CheckConstraint("ck_payments_method", "method IN ('bank_transfer', 'cheque', 'cash', 'other')");
                    table.CheckConstraint("ck_payments_status", "status IN ('scheduled', 'released', 'executed', 'failed', 'cancelled', 'reversed')");
                    table.ForeignKey(
                        name: "fk_payments_payment_batches_tenant_id_payment_batch_id",
                        columns: x => new { x.tenant_id, x.payment_batch_id },
                        principalSchema: "procurement",
                        principalTable: "payment_batches",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "payment_allocations",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cash_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    paid_ex_vat_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    settled_fraction = table.Column<decimal>(type: "numeric(18,12)", precision: 18, scale: 12, nullable: false),
                    work_package_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payment_allocations", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_payment_allocations_amount", "cash_amount > 0");
                    table.CheckConstraint("ck_payment_allocations_fraction", "settled_fraction >= 0 AND settled_fraction <= 1");
                    table.ForeignKey(
                        name: "fk_payment_allocations_payments_tenant_id_payment_id",
                        columns: x => new { x.tenant_id, x.payment_id },
                        principalSchema: "procurement",
                        principalTable: "payments",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_payment_allocations_tenant_id_payment_id",
                schema: "procurement",
                table: "payment_allocations",
                columns: new[] { "tenant_id", "payment_id" });

            migrationBuilder.CreateIndex(
                name: "ix_payment_allocations_tenant_invoice",
                schema: "procurement",
                table: "payment_allocations",
                columns: new[] { "tenant_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "ix_payment_batches_tenant_project_status",
                schema: "procurement",
                table: "payment_batches",
                columns: new[] { "tenant_id", "project_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_payments_tenant_id_payment_batch_id",
                schema: "procurement",
                table: "payments",
                columns: new[] { "tenant_id", "payment_batch_id" });

            migrationBuilder.CreateIndex(
                name: "ix_payments_tenant_supplier_date",
                schema: "procurement",
                table: "payments",
                columns: new[] { "tenant_id", "supplier_id", "scheduled_date" });

            migrationBuilder.CreateIndex(
                name: "ux_payments_tenant_number",
                schema: "procurement",
                table: "payments",
                columns: new[] { "tenant_id", "payment_number" },
                unique: true,
                filter: "payment_number IS NOT NULL");

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION procurement.assert_invoice_payment_allocation_cap(
                    p_tenant_id uuid,
                    p_invoice_id uuid)
                RETURNS void
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    invoice_net_payable numeric(18,4);
                    allocated_amount numeric(18,4);
                BEGIN
                    SELECT total_amount
                    INTO invoice_net_payable
                    FROM procurement.supplier_invoices
                    WHERE tenant_id = p_tenant_id AND id = p_invoice_id
                    FOR UPDATE;

                    IF invoice_net_payable IS NULL THEN
                        RAISE EXCEPTION 'Payment allocation refers to a missing supplier invoice';
                    END IF;

                    SELECT COALESCE(SUM(allocation.cash_amount), 0)
                    INTO allocated_amount
                    FROM procurement.payment_allocations AS allocation
                    INNER JOIN procurement.payments AS payment
                        ON payment.tenant_id = allocation.tenant_id
                       AND payment.id = allocation.payment_id
                    WHERE allocation.tenant_id = p_tenant_id
                      AND allocation.invoice_id = p_invoice_id
                      AND payment.status IN ('scheduled', 'released', 'executed');

                    IF allocated_amount > invoice_net_payable THEN
                        RAISE EXCEPTION 'procurement.payment_exceeds_outstanding: scheduled and executed allocations exceed invoice net payable';
                    END IF;
                END;
                $$;

                CREATE OR REPLACE FUNCTION procurement.enforce_invoice_payment_allocation_cap()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        PERFORM procurement.assert_invoice_payment_allocation_cap(OLD.tenant_id, OLD.invoice_id);
                    ELSE
                        PERFORM procurement.assert_invoice_payment_allocation_cap(NEW.tenant_id, NEW.invoice_id);
                        IF TG_OP = 'UPDATE' AND
                           (OLD.tenant_id <> NEW.tenant_id OR OLD.invoice_id <> NEW.invoice_id) THEN
                            PERFORM procurement.assert_invoice_payment_allocation_cap(OLD.tenant_id, OLD.invoice_id);
                        END IF;
                    END IF;
                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER trg_payment_allocation_invoice_cap
                AFTER INSERT OR UPDATE OR DELETE ON procurement.payment_allocations
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW
                EXECUTE FUNCTION procurement.enforce_invoice_payment_allocation_cap();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_payment_allocation_invoice_cap ON procurement.payment_allocations;
                DROP FUNCTION IF EXISTS procurement.enforce_invoice_payment_allocation_cap();
                DROP FUNCTION IF EXISTS procurement.assert_invoice_payment_allocation_cap(uuid, uuid);
                """);

            migrationBuilder.DropTable(
                name: "payment_allocations",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "payments",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "payment_batches",
                schema: "procurement");
        }
    }
}
