using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Contracts.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRetentionHoldAndRelease : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "closeout_gate_facts",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    handover_type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    handover_package_id = table.Column<Guid>(type: "uuid", nullable: true),
                    handover_completed_on = table.Column<DateOnly>(type: "date", nullable: true),
                    open_critical_punch_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    open_punch_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    as_of = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_event_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_closeout_gate_facts", x => x.id);
                    table.CheckConstraint("ck_closeout_gate_facts_handover_type", "handover_type IN ('preliminary','final')");
                    table.CheckConstraint("ck_closeout_gate_facts_punch_counts", "open_critical_punch_count >= 0 AND open_punch_count >= 0");
                });

            migrationBuilder.CreateTable(
                name: "contract_retention_release_rules",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stage = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    release_pct_of_held = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    requires_no_open_critical_punch = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    dlp_months_after = table.Column<int>(type: "integer", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contract_retention_release_rules", x => x.id);
                    table.CheckConstraint("ck_retention_release_rules_dlp_months", "(stage = 'after_dlp' AND dlp_months_after IS NOT NULL AND dlp_months_after > 0) OR (stage <> 'after_dlp' AND dlp_months_after IS NULL)");
                    table.CheckConstraint("ck_retention_release_rules_pct", "release_pct_of_held > 0 AND release_pct_of_held <= 100");
                    table.CheckConstraint("ck_retention_release_rules_stage", "stage IN ('preliminary_handover','final_handover','after_dlp')");
                    table.ForeignKey(
                        name: "fk_contract_retention_release_rules_contract_versions_contract",
                        column: x => x.contract_version_id,
                        principalSchema: "contracts",
                        principalTable: "contract_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "retention_ledger",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entry_type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    balance_after = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: true),
                    release_id = table.Column<Guid>(type: "uuid", nullable: true),
                    entry_date = table.Column<DateOnly>(type: "date", nullable: false),
                    reverses_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_retention_ledger", x => x.id);
                    table.CheckConstraint("ck_retention_ledger_amount_positive", "amount > 0");
                    table.CheckConstraint("ck_retention_ledger_balance_non_negative", "balance_after >= 0");
                    table.CheckConstraint("ck_retention_ledger_entry_type", "entry_type IN ('held','released','reversal')");
                    table.CheckConstraint("ck_retention_ledger_source_links", "(entry_type <> 'held' OR application_id IS NOT NULL) AND (entry_type <> 'released' OR release_id IS NOT NULL) AND (entry_type <> 'reversal' OR reverses_entry_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_retention_ledger_contracts_contract_id",
                        column: x => x.contract_id,
                        principalSchema: "contracts",
                        principalTable: "contracts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_retention_ledger_retention_ledger_reverses_entry_id",
                        column: x => x.reverses_entry_id,
                        principalSchema: "contracts",
                        principalTable: "retention_ledger",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "retention_releases",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    release_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    stage = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    requested_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    approved_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    gate_snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    expected_receipt_date = table.Column<DateOnly>(type: "date", nullable: true),
                    approval_instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_retention_releases", x => x.id);
                    table.CheckConstraint("ck_retention_releases_amounts", "requested_amount > 0 AND (approved_amount IS NULL OR (approved_amount > 0 AND approved_amount <= requested_amount))");
                    table.CheckConstraint("ck_retention_releases_stage", "stage IN ('preliminary_handover','final_handover','after_dlp')");
                    table.CheckConstraint("ck_retention_releases_status", "status IN ('requested','approved','invoiced','collected','rejected','cancelled')");
                    table.ForeignKey(
                        name: "fk_retention_releases_contracts_contract_id",
                        column: x => x.contract_id,
                        principalSchema: "contracts",
                        principalTable: "contracts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "uq_closeout_gate_facts_project_handover",
                schema: "contracts",
                table: "closeout_gate_facts",
                columns: new[] { "tenant_id", "project_id", "handover_type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_contract_retention_release_rules_contract_version_id",
                schema: "contracts",
                table: "contract_retention_release_rules",
                column: "contract_version_id");

            migrationBuilder.CreateIndex(
                name: "uq_contract_retention_release_rules_version_stage",
                schema: "contracts",
                table: "contract_retention_release_rules",
                columns: new[] { "tenant_id", "contract_version_id", "stage" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_retention_ledger_contract_entry_date",
                schema: "contracts",
                table: "retention_ledger",
                columns: new[] { "tenant_id", "contract_id", "entry_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_retention_ledger_contract_id",
                schema: "contracts",
                table: "retention_ledger",
                column: "contract_id");

            migrationBuilder.CreateIndex(
                name: "ix_retention_ledger_reverses_entry_id",
                schema: "contracts",
                table: "retention_ledger",
                column: "reverses_entry_id");

            migrationBuilder.CreateIndex(
                name: "uq_retention_ledger_held_application",
                schema: "contracts",
                table: "retention_ledger",
                columns: new[] { "tenant_id", "application_id" },
                unique: true,
                filter: "entry_type = 'held' AND application_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "uq_retention_ledger_released_release",
                schema: "contracts",
                table: "retention_ledger",
                columns: new[] { "tenant_id", "release_id" },
                unique: true,
                filter: "entry_type = 'released' AND release_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "uq_retention_ledger_reverses_entry",
                schema: "contracts",
                table: "retention_ledger",
                columns: new[] { "tenant_id", "reverses_entry_id" },
                unique: true,
                filter: "reverses_entry_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_retention_releases_contract_id",
                schema: "contracts",
                table: "retention_releases",
                column: "contract_id");

            migrationBuilder.CreateIndex(
                name: "uq_retention_releases_active_stage",
                schema: "contracts",
                table: "retention_releases",
                columns: new[] { "tenant_id", "contract_id", "stage" },
                unique: true,
                filter: "status IN ('requested','approved','invoiced','collected')");

            migrationBuilder.CreateIndex(
                name: "uq_retention_releases_release_number",
                schema: "contracts",
                table: "retention_releases",
                columns: new[] { "tenant_id", "release_number" },
                unique: true);

            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "contract_retention_release_rules");
            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "retention_ledger");
            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "retention_releases");
            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "closeout_gate_facts");

            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION contracts.reject_retention_ledger_mutation() RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'contracts.retention_ledger is append-only; % is not permitted.', TG_OP;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trg_retention_ledger_append_only
                BEFORE UPDATE OR DELETE ON contracts.retention_ledger
                FOR EACH ROW EXECUTE FUNCTION contracts.reject_retention_ledger_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_retention_ledger_append_only ON contracts.retention_ledger;
                DROP FUNCTION IF EXISTS contracts.reject_retention_ledger_mutation();
                """);

            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "closeout_gate_facts");
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "retention_releases");
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "retention_ledger");
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "contract_retention_release_rules");

            migrationBuilder.DropTable(
                name: "closeout_gate_facts",
                schema: "contracts");

            migrationBuilder.DropTable(
                name: "contract_retention_release_rules",
                schema: "contracts");

            migrationBuilder.DropTable(
                name: "retention_ledger",
                schema: "contracts");

            migrationBuilder.DropTable(
                name: "retention_releases",
                schema: "contracts");
        }
    }
}
