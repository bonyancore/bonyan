using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Contracts.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMeasurementAndPaymentApplications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "executed_quantity_facts",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    activity_id = table.Column<Guid>(type: "uuid", nullable: true),
                    progress_record_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    executed_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    progress_pct = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: true),
                    is_verified = table.Column<bool>(type: "boolean", nullable: false),
                    verified_by = table.Column<Guid>(type: "uuid", nullable: true),
                    verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recorded_on = table.Column<DateOnly>(type: "date", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_executed_quantity_facts", x => x.id);
                    table.CheckConstraint("ck_exec_qty_facts_verified_only", "is_verified = true");
                    table.CheckConstraint("ck_exec_qty_facts_version_positive", "version > 0");
                });

            migrationBuilder.CreateTable(
                name: "measurement_sheets",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sheet_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    period_no = table.Column<int>(type: "integer", nullable: false),
                    period_start = table.Column<DateOnly>(type: "date", nullable: false),
                    period_end = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    verified_by = table.Column<Guid>(type: "uuid", nullable: true),
                    verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    locked_by_application_id = table.Column<Guid>(type: "uuid", nullable: true),
                    row_version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_measurement_sheets", x => x.id);
                    table.CheckConstraint("ck_ms_period_dates", "period_end >= period_start");
                    table.CheckConstraint("ck_ms_period_no_positive", "period_no > 0");
                    table.CheckConstraint("ck_ms_status", "status IN ('draft','verified','locked')");
                    table.ForeignKey(
                        name: "fk_measurement_sheets_contracts_contract_id",
                        column: x => x.contract_id,
                        principalSchema: "contracts",
                        principalTable: "contracts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "measurement_lines",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sheet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    boq_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    previous_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    current_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    cumulative_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    suggested_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    source_fact_ids = table.Column<Guid[]>(type: "uuid[]", nullable: true),
                    is_correction = table.Column<bool>(type: "boolean", nullable: false),
                    correction_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_verified = table.Column<bool>(type: "boolean", nullable: false),
                    over_boq = table.Column<bool>(type: "boolean", nullable: false),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    row_version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_measurement_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_measurement_lines_boq_items_boq_item_id",
                        column: x => x.boq_item_id,
                        principalSchema: "contracts",
                        principalTable: "boq_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_measurement_lines_measurement_sheets_sheet_id",
                        column: x => x.sheet_id,
                        principalSchema: "contracts",
                        principalTable: "measurement_sheets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "payment_applications",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    revision_no = table.Column<int>(type: "integer", nullable: false),
                    period_no = table.Column<int>(type: "integer", nullable: false),
                    measurement_sheet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_start = table.Column<DateOnly>(type: "date", nullable: false),
                    period_end = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    period_work_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    variation_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    gross_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    advance_recovery_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    retention_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    deductions_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    net_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    vat_rate_pct = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    vat_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    payable_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    cumulative_work_to_date = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    previous_certified_gross = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    calc_formula_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    calc_inputs_json = table.Column<string>(type: "jsonb", nullable: false),
                    calc_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    prepared_by = table.Column<Guid>(type: "uuid", nullable: false),
                    reviewed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    submitted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    submission_channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    expected_certification_date = table.Column<DateOnly>(type: "date", nullable: true),
                    returned_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    approval_instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_over_boq_acknowledged = table.Column<bool>(type: "boolean", nullable: false),
                    supersedes_id = table.Column<Guid>(type: "uuid", nullable: true),
                    row_version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payment_applications", x => x.id);
                    table.CheckConstraint("ck_pa_period_no_positive", "period_no > 0");
                    table.CheckConstraint("ck_pa_revision_no_non_negative", "revision_no >= 0");
                    table.CheckConstraint("ck_pa_status", "status IN ('draft','pending_review','reviewed','submitted','returned','certified','invoiced','partially_collected','collected','cancelled')");
                    table.ForeignKey(
                        name: "fk_payment_applications_contracts_contract_id",
                        column: x => x.contract_id,
                        principalSchema: "contracts",
                        principalTable: "contracts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_payment_applications_measurement_sheets_measurement_sheet_id",
                        column: x => x.measurement_sheet_id,
                        principalSchema: "contracts",
                        principalTable: "measurement_sheets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "certificates",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    certificate_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    external_ref = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    certified_date = table.Column<DateOnly>(type: "date", nullable: false),
                    received_date = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    certified_work_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    certified_variation_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    certified_gross = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    certified_advance_recovery = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    certified_retention = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    certified_deductions = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    certified_net = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    certified_vat = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    certified_payable = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    difference_gross = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    difference_payable = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    certified_pdf_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recorded_by = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_certificates", x => x.id);
                    table.ForeignKey(
                        name: "fk_certificates_payment_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "contracts",
                        principalTable: "payment_applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "payment_application_deductions",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deduction_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    reference_document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tax_code_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payment_application_deductions", x => x.id);
                    table.CheckConstraint("ck_pa_deduction_amount_positive", "amount > 0");
                    table.CheckConstraint("ck_pa_deduction_type", "deduction_type IN ('back_charge','penalty','withholding_tax','other')");
                    table.ForeignKey(
                        name: "fk_payment_application_deductions_payment_applications_applica",
                        column: x => x.application_id,
                        principalSchema: "contracts",
                        principalTable: "payment_applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "payment_application_lines",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    boq_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    previous_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    current_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    cumulative_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    previous_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    current_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    cumulative_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    boq_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    over_boq = table.Column<bool>(type: "boolean", nullable: false),
                    progress_verified = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payment_application_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_payment_application_lines_boq_items_boq_item_id",
                        column: x => x.boq_item_id,
                        principalSchema: "contracts",
                        principalTable: "boq_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_payment_application_lines_payment_applications_application_",
                        column: x => x.application_id,
                        principalSchema: "contracts",
                        principalTable: "payment_applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "certificate_differences",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    certificate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    application_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    submitted_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    certified_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    difference_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    explanation = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    dispute_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    resolved_in_application_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_certificate_differences", x => x.id);
                    table.CheckConstraint("ck_cert_diff_dispute_status", "dispute_status IN ('accepted','disputed','resolved','written_off')");
                    table.CheckConstraint("ck_cert_diff_reason", "reason_code IN ('quantity_not_accepted','rate_dispute','work_not_inspected','missing_documents','variation_not_accepted','arithmetic_correction','deduction_added','other')");
                    table.CheckConstraint("ck_cert_diff_scope", "scope IN ('line','variation','advance','retention','deduction','vat','other')");
                    table.ForeignKey(
                        name: "fk_certificate_differences_certificates_certificate_id",
                        column: x => x.certificate_id,
                        principalSchema: "contracts",
                        principalTable: "certificates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cert_diff_certificate",
                schema: "contracts",
                table: "certificate_differences",
                columns: new[] { "tenant_id", "certificate_id" });

            migrationBuilder.CreateIndex(
                name: "ix_certificate_differences_certificate_id",
                schema: "contracts",
                table: "certificate_differences",
                column: "certificate_id");

            migrationBuilder.CreateIndex(
                name: "uq_certificates_application",
                schema: "contracts",
                table: "certificates",
                column: "application_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_certificates_contract_number",
                schema: "contracts",
                table: "certificates",
                columns: new[] { "tenant_id", "contract_id", "certificate_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_exec_qty_facts_project_wp_date",
                schema: "contracts",
                table: "executed_quantity_facts",
                columns: new[] { "tenant_id", "project_id", "work_package_id", "recorded_on" });

            migrationBuilder.CreateIndex(
                name: "uq_exec_qty_facts_record_version",
                schema: "contracts",
                table: "executed_quantity_facts",
                columns: new[] { "tenant_id", "progress_record_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_measurement_lines_boq_item_id",
                schema: "contracts",
                table: "measurement_lines",
                column: "boq_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_measurement_lines_sheet_id",
                schema: "contracts",
                table: "measurement_lines",
                column: "sheet_id");

            migrationBuilder.CreateIndex(
                name: "uq_measurement_lines_sheet_boq",
                schema: "contracts",
                table: "measurement_lines",
                columns: new[] { "tenant_id", "sheet_id", "boq_item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_measurement_sheets_contract_id",
                schema: "contracts",
                table: "measurement_sheets",
                column: "contract_id");

            migrationBuilder.CreateIndex(
                name: "uq_ms_contract_period_no",
                schema: "contracts",
                table: "measurement_sheets",
                columns: new[] { "tenant_id", "contract_id", "period_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_ms_contract_sheet_number",
                schema: "contracts",
                table: "measurement_sheets",
                columns: new[] { "tenant_id", "contract_id", "sheet_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pa_deductions_application",
                schema: "contracts",
                table: "payment_application_deductions",
                columns: new[] { "tenant_id", "application_id" });

            migrationBuilder.CreateIndex(
                name: "ix_payment_application_deductions_application_id",
                schema: "contracts",
                table: "payment_application_deductions",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_payment_application_lines_application_id",
                schema: "contracts",
                table: "payment_application_lines",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_payment_application_lines_boq_item_id",
                schema: "contracts",
                table: "payment_application_lines",
                column: "boq_item_id");

            migrationBuilder.CreateIndex(
                name: "uq_pa_lines_app_boq",
                schema: "contracts",
                table: "payment_application_lines",
                columns: new[] { "tenant_id", "application_id", "boq_item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pa_project_status",
                schema: "contracts",
                table: "payment_applications",
                columns: new[] { "tenant_id", "project_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_payment_applications_contract_id",
                schema: "contracts",
                table: "payment_applications",
                column: "contract_id");

            migrationBuilder.CreateIndex(
                name: "ix_payment_applications_measurement_sheet_id",
                schema: "contracts",
                table: "payment_applications",
                column: "measurement_sheet_id");

            migrationBuilder.CreateIndex(
                name: "uq_pa_contract_number_revision",
                schema: "contracts",
                table: "payment_applications",
                columns: new[] { "tenant_id", "contract_id", "application_number", "revision_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_pa_contract_period_revision",
                schema: "contracts",
                table: "payment_applications",
                columns: new[] { "tenant_id", "contract_id", "period_no", "revision_no" },
                unique: true,
                filter: "status <> 'cancelled'");

            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "executed_quantity_facts");
            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "measurement_sheets");
            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "measurement_lines");
            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "payment_applications");
            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "payment_application_lines");
            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "payment_application_deductions");
            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "certificates");
            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "certificate_differences");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "certificate_differences");
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "certificates");
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "payment_application_deductions");
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "payment_application_lines");
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "payment_applications");
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "measurement_lines");
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "measurement_sheets");
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "executed_quantity_facts");
            migrationBuilder.DropTable(
                name: "certificate_differences",
                schema: "contracts");

            migrationBuilder.DropTable(
                name: "executed_quantity_facts",
                schema: "contracts");

            migrationBuilder.DropTable(
                name: "measurement_lines",
                schema: "contracts");

            migrationBuilder.DropTable(
                name: "payment_application_deductions",
                schema: "contracts");

            migrationBuilder.DropTable(
                name: "payment_application_lines",
                schema: "contracts");

            migrationBuilder.DropTable(
                name: "certificates",
                schema: "contracts");

            migrationBuilder.DropTable(
                name: "payment_applications",
                schema: "contracts");

            migrationBuilder.DropTable(
                name: "measurement_sheets",
                schema: "contracts");
        }
    }
}
