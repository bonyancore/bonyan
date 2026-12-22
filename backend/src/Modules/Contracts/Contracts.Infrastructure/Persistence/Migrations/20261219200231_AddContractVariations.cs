using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Contracts.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddContractVariations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "variation_orders",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variation_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    variation_type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    estimated_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    approved_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    time_impact_days = table.Column<int>(type: "integer", nullable: true),
                    boq_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reference_doc = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    submitted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_variation_orders", x => x.id);
                    table.CheckConstraint("ck_variation_orders_amount_sign", "(variation_type = 'addition' AND estimated_amount > 0) OR (variation_type = 'omission' AND estimated_amount < 0) OR (variation_type = 'substitution')");
                    table.CheckConstraint("ck_variation_orders_status", "status IN ('draft','submitted','approved','rejected')");
                    table.CheckConstraint("ck_variation_orders_type", "variation_type IN ('addition','omission','substitution')");
                    table.ForeignKey(
                        name: "fk_variation_orders_boq_items_boq_item_id",
                        column: x => x.boq_item_id,
                        principalSchema: "contracts",
                        principalTable: "boq_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_variation_orders_contracts_contract_id",
                        column: x => x.contract_id,
                        principalSchema: "contracts",
                        principalTable: "contracts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_variation_orders_boq_item_id",
                schema: "contracts",
                table: "variation_orders",
                column: "boq_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_variation_orders_contract_id",
                schema: "contracts",
                table: "variation_orders",
                column: "contract_id");

            migrationBuilder.CreateIndex(
                name: "ix_variation_orders_contract_status",
                schema: "contracts",
                table: "variation_orders",
                columns: new[] { "tenant_id", "contract_id", "status" });

            migrationBuilder.CreateIndex(
                name: "uq_variation_orders_number",
                schema: "contracts",
                table: "variation_orders",
                columns: new[] { "tenant_id", "variation_number" },
                unique: true);

            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "variation_orders");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "variation_orders");

            migrationBuilder.DropTable(
                name: "variation_orders",
                schema: "contracts");
        }
    }
}
