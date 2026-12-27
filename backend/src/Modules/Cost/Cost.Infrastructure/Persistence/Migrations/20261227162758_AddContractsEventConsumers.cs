using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cost.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddContractsEventConsumers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "budget_revision_proposals",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    budget_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variation_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variation_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    variation_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    approved_amount = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    time_impact_days = table.Column<int>(type: "integer", nullable: true),
                    boq_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: false),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source_event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_budget_revision_proposals", x => x.id);
                    table.CheckConstraint("ck_budget_revision_proposals_sign", "(variation_type = 'addition' AND approved_amount > 0) OR (variation_type = 'omission' AND approved_amount < 0) OR variation_type = 'substitution'");
                    table.CheckConstraint("ck_budget_revision_proposals_status", "status IN ('pending')");
                    table.CheckConstraint("ck_budget_revision_proposals_type", "variation_type IN ('addition','omission','substitution')");
                });

            migrationBuilder.CreateTable(
                name: "contract_values",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    contract_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    contract_value = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    boq_total = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    retention_pct = table.Column<decimal>(type: "numeric(7,4)", nullable: false),
                    advance_pct = table.Column<decimal>(type: "numeric(7,4)", nullable: false),
                    advance_recovery_pct = table.Column<decimal>(type: "numeric(7,4)", nullable: false),
                    vat_rate_pct = table.Column<decimal>(type: "numeric(7,4)", nullable: false),
                    payment_terms_days = table.Column<int>(type: "integer", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    completion_date = table.Column<DateOnly>(type: "date", nullable: false),
                    signed_date = table.Column<DateOnly>(type: "date", nullable: false),
                    source_event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contract_values", x => x.id);
                    table.CheckConstraint("ck_contract_values_dates", "completion_date >= start_date");
                    table.CheckConstraint("ck_contract_values_pcts", "retention_pct >= 0 AND retention_pct <= 100 AND advance_pct >= 0 AND advance_pct <= 100 AND advance_recovery_pct >= 0 AND advance_recovery_pct <= 100 AND vat_rate_pct >= 0 AND vat_rate_pct <= 100");
                    table.CheckConstraint("ck_contract_values_values_non_negative", "contract_value >= 0 AND boq_total >= 0");
                });

            migrationBuilder.CreateTable(
                name: "revenue_certifications",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    certificate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    certified_gross = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    certified_retention = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    certified_advance_recovery = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    certified_net = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    certified_vat = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    certified_payable = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    certified_date = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: true),
                    original_posting_date = table.Column<DateOnly>(type: "date", nullable: true),
                    is_late_posting = table.Column<bool>(type: "boolean", nullable: false),
                    is_suspended = table.Column<bool>(type: "boolean", nullable: false),
                    source_event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_revenue_certifications", x => x.id);
                    table.CheckConstraint("ck_revenue_certifications_deductions_non_negative", "certified_retention >= 0 AND certified_advance_recovery >= 0 AND certified_vat >= 0");
                    table.CheckConstraint("ck_revenue_certifications_gross_non_negative", "certified_gross >= 0");
                    table.CheckConstraint("ck_revenue_certifications_net_bound", "certified_net <= certified_gross - certified_retention - certified_advance_recovery");
                    table.CheckConstraint("ck_revenue_certifications_payable", "certified_payable = certified_net + certified_vat");
                });

            migrationBuilder.CreateTable(
                name: "revenue_certification_lines",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    certification_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_package_id = table.Column<Guid>(type: "uuid", nullable: true),
                    gross_amount = table.Column<decimal>(type: "numeric(18,4)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_revenue_certification_lines", x => x.id);
                    table.CheckConstraint("ck_revenue_certification_lines_amount_positive", "gross_amount > 0");
                    table.ForeignKey(
                        name: "fk_revenue_certification_lines_revenue_certifications_certific",
                        column: x => x.certification_id,
                        principalSchema: "cost",
                        principalTable: "revenue_certifications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_budget_revision_proposals_tenant_project_status",
                schema: "cost",
                table: "budget_revision_proposals",
                columns: new[] { "tenant_id", "project_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_budget_revision_proposals_tenant_variation",
                schema: "cost",
                table: "budget_revision_proposals",
                columns: new[] { "tenant_id", "variation_order_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_contract_values_tenant_project",
                schema: "cost",
                table: "contract_values",
                columns: new[] { "tenant_id", "project_id" });

            migrationBuilder.CreateIndex(
                name: "ux_contract_values_tenant_contract",
                schema: "cost",
                table: "contract_values",
                columns: new[] { "tenant_id", "contract_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_revenue_certification_lines_certification_id",
                schema: "cost",
                table: "revenue_certification_lines",
                column: "certification_id");

            migrationBuilder.CreateIndex(
                name: "ix_revenue_certification_lines_tenant_certification",
                schema: "cost",
                table: "revenue_certification_lines",
                columns: new[] { "tenant_id", "certification_id" });

            migrationBuilder.CreateIndex(
                name: "ux_revenue_certification_lines_tenant_application_wp",
                schema: "cost",
                table: "revenue_certification_lines",
                columns: new[] { "tenant_id", "certification_id", "work_package_id" },
                unique: true,
                filter: "work_package_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_revenue_certifications_tenant_project_date",
                schema: "cost",
                table: "revenue_certifications",
                columns: new[] { "tenant_id", "project_id", "certified_date" });

            migrationBuilder.CreateIndex(
                name: "ix_revenue_certifications_tenant_project_period",
                schema: "cost",
                table: "revenue_certifications",
                columns: new[] { "tenant_id", "project_id", "period_id" });

            migrationBuilder.CreateIndex(
                name: "ux_revenue_certifications_tenant_application",
                schema: "cost",
                table: "revenue_certifications",
                columns: new[] { "tenant_id", "application_id" },
                unique: true);

            migrationBuilder.EnableTenantRowLevelSecurity(CostDbContext.Schema, "budget_revision_proposals");
            migrationBuilder.EnableTenantRowLevelSecurity(CostDbContext.Schema, "contract_values");
            migrationBuilder.EnableTenantRowLevelSecurity(CostDbContext.Schema, "revenue_certifications");
            migrationBuilder.EnableTenantRowLevelSecurity(CostDbContext.Schema, "revenue_certification_lines");

            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT FROM pg_roles WHERE rolname = 'app') THEN
                        GRANT SELECT, INSERT, UPDATE, DELETE ON
                            cost.budget_revision_proposals,
                            cost.contract_values,
                            cost.revenue_certifications,
                            cost.revenue_certification_lines TO app;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity(CostDbContext.Schema, "revenue_certification_lines");
            migrationBuilder.DisableTenantRowLevelSecurity(CostDbContext.Schema, "revenue_certifications");
            migrationBuilder.DisableTenantRowLevelSecurity(CostDbContext.Schema, "contract_values");
            migrationBuilder.DisableTenantRowLevelSecurity(CostDbContext.Schema, "budget_revision_proposals");

            migrationBuilder.DropTable(
                name: "budget_revision_proposals",
                schema: "cost");

            migrationBuilder.DropTable(
                name: "contract_values",
                schema: "cost");

            migrationBuilder.DropTable(
                name: "revenue_certification_lines",
                schema: "cost");

            migrationBuilder.DropTable(
                name: "revenue_certifications",
                schema: "cost");
        }
    }
}
