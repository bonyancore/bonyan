using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Contracts.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HardenContractsConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "origin_variation_id",
                schema: "contracts",
                table: "boq_items",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_contracts_active_status",
                schema: "contracts",
                table: "contracts",
                columns: new[] { "tenant_id", "status" },
                filter: "status IN ('signed','active')");

            migrationBuilder.CreateIndex(
                name: "ix_contracts_created_at_id",
                schema: "contracts",
                table: "contracts",
                columns: new[] { "tenant_id", "created_at", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.AddCheckConstraint(
                name: "ck_contracts_status",
                schema: "contracts",
                table: "contracts",
                sql: "status IN ('draft','signed','active','suspended','completed','terminated','closed')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_contracts_type",
                schema: "contracts",
                table: "contracts",
                sql: "contract_type IN ('measure','lump_sum','cost_plus','design_build')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_contracts_value_non_negative",
                schema: "contracts",
                table: "contracts",
                sql: "original_contract_value >= 0 AND current_contract_value >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_contract_versions_supersedes_id",
                schema: "contracts",
                table: "contract_versions",
                column: "supersedes_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_contract_versions_dates",
                schema: "contracts",
                table: "contract_versions",
                sql: "completion_date >= start_date");

            migrationBuilder.AddCheckConstraint(
                name: "ck_contract_versions_pcts",
                schema: "contracts",
                table: "contract_versions",
                sql: "advance_pct >= 0 AND advance_pct <= 100 AND advance_recovery_pct >= 0 AND advance_recovery_pct <= 100 AND retention_pct >= 0 AND retention_pct <= 100 AND vat_rate_pct >= 0 AND vat_rate_pct <= 100");

            migrationBuilder.AddCheckConstraint(
                name: "ck_contract_versions_status",
                schema: "contracts",
                table: "contract_versions",
                sql: "status IN ('draft','signed')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_contract_versions_value_non_negative",
                schema: "contracts",
                table: "contract_versions",
                sql: "contract_value >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_boq_items_parent_id",
                schema: "contracts",
                table: "boq_items",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ix_boq_items_sort_order",
                schema: "contracts",
                table: "boq_items",
                columns: new[] { "tenant_id", "contract_id", "sort_order" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_boq_items_group_zero_amounts",
                schema: "contracts",
                table: "boq_items",
                sql: "kind <> 'group' OR (original_qty = 0 AND current_qty = 0 AND original_rate = 0 AND current_rate = 0 AND original_amount = 0 AND current_amount = 0)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_boq_items_kind",
                schema: "contracts",
                table: "boq_items",
                sql: "kind IN ('group','item','provisional','daywork')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_boq_items_non_negative",
                schema: "contracts",
                table: "boq_items",
                sql: "original_qty >= 0 AND current_qty >= 0 AND original_rate >= 0 AND current_rate >= 0");

            migrationBuilder.AddForeignKey(
                name: "fk_boq_items_boq_items_parent_id",
                schema: "contracts",
                table: "boq_items",
                column: "parent_id",
                principalSchema: "contracts",
                principalTable: "boq_items",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_contract_versions_contract_versions_supersedes_id",
                schema: "contracts",
                table: "contract_versions",
                column: "supersedes_id",
                principalSchema: "contracts",
                principalTable: "contract_versions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_boq_items_boq_items_parent_id",
                schema: "contracts",
                table: "boq_items");

            migrationBuilder.DropForeignKey(
                name: "fk_contract_versions_contract_versions_supersedes_id",
                schema: "contracts",
                table: "contract_versions");

            migrationBuilder.DropIndex(
                name: "ix_contracts_active_status",
                schema: "contracts",
                table: "contracts");

            migrationBuilder.DropIndex(
                name: "ix_contracts_created_at_id",
                schema: "contracts",
                table: "contracts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_contracts_status",
                schema: "contracts",
                table: "contracts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_contracts_type",
                schema: "contracts",
                table: "contracts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_contracts_value_non_negative",
                schema: "contracts",
                table: "contracts");

            migrationBuilder.DropIndex(
                name: "ix_contract_versions_supersedes_id",
                schema: "contracts",
                table: "contract_versions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_contract_versions_dates",
                schema: "contracts",
                table: "contract_versions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_contract_versions_pcts",
                schema: "contracts",
                table: "contract_versions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_contract_versions_status",
                schema: "contracts",
                table: "contract_versions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_contract_versions_value_non_negative",
                schema: "contracts",
                table: "contract_versions");

            migrationBuilder.DropIndex(
                name: "ix_boq_items_parent_id",
                schema: "contracts",
                table: "boq_items");

            migrationBuilder.DropIndex(
                name: "ix_boq_items_sort_order",
                schema: "contracts",
                table: "boq_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_boq_items_group_zero_amounts",
                schema: "contracts",
                table: "boq_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_boq_items_kind",
                schema: "contracts",
                table: "boq_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_boq_items_non_negative",
                schema: "contracts",
                table: "boq_items");

            migrationBuilder.DropColumn(
                name: "origin_variation_id",
                schema: "contracts",
                table: "boq_items");
        }
    }
}
