using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Contracts.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddContractGuarantees : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "guarantees",
                schema: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    guarantee_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    guarantee_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    bank_party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bank_ref = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    issue_date = table.Column<DateOnly>(type: "date", nullable: false),
                    expiry_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    reduces_with_advance = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    current_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    renewed_from_id = table.Column<Guid>(type: "uuid", nullable: true),
                    release_date = table.Column<DateOnly>(type: "date", nullable: true),
                    alert_sent_30 = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    alert_sent_7 = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_guarantees", x => x.id);
                    table.CheckConstraint("ck_guarantees_amounts", "amount > 0 AND current_amount >= 0 AND current_amount <= amount");
                    table.CheckConstraint("ck_guarantees_dates", "expiry_date > issue_date");
                    table.CheckConstraint("ck_guarantees_status", "status IN ('active','expiring','renewed','expired','released','called')");
                    table.CheckConstraint("ck_guarantees_type", "guarantee_type IN ('performance','advance_payment','retention_bond','other')");
                    table.ForeignKey(
                        name: "fk_guarantees_contracts_contract_id",
                        column: x => x.contract_id,
                        principalSchema: "contracts",
                        principalTable: "contracts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_guarantees_guarantees_renewed_from_id",
                        column: x => x.renewed_from_id,
                        principalSchema: "contracts",
                        principalTable: "guarantees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_guarantees_active_expiry",
                schema: "contracts",
                table: "guarantees",
                columns: new[] { "tenant_id", "expiry_date" },
                filter: "status IN ('active','expiring')");

            migrationBuilder.CreateIndex(
                name: "ix_guarantees_contract_id",
                schema: "contracts",
                table: "guarantees",
                columns: new[] { "tenant_id", "contract_id" });

            migrationBuilder.CreateIndex(
                name: "ix_guarantees_contract_id1",
                schema: "contracts",
                table: "guarantees",
                column: "contract_id");

            migrationBuilder.CreateIndex(
                name: "ix_guarantees_renewed_from_id",
                schema: "contracts",
                table: "guarantees",
                column: "renewed_from_id");

            migrationBuilder.CreateIndex(
                name: "uq_guarantees_guarantee_number",
                schema: "contracts",
                table: "guarantees",
                columns: new[] { "tenant_id", "guarantee_number" },
                unique: true);

            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "guarantees");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "guarantees");

            migrationBuilder.DropTable(
                name: "guarantees",
                schema: "contracts");
        }
    }
}
