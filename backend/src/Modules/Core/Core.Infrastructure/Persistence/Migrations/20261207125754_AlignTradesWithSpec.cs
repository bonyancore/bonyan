using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AlignTradesWithSpec : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_trades_units_tenant_id_second_unit_code",
                schema: "core",
                table: "trades");

            migrationBuilder.DropIndex(
                name: "ix_trades_tenant_id_second_unit_code",
                schema: "core",
                table: "trades");

            migrationBuilder.RenameColumn(
                name: "second_unit_code",
                schema: "core",
                table: "trades",
                newName: "secondary_unit_code");

            migrationBuilder.RenameColumn(
                name: "is_active",
                schema: "core",
                table: "trades",
                newName: "is_enabled");

            migrationBuilder.AddColumn<Guid>(
                name: "template_item_id",
                schema: "core",
                table: "work_packages",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_time_related",
                schema: "core",
                table: "trades",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "typical_measure_text",
                schema: "core",
                table: "trades",
                type: "text",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "ak_work_packages_tenant_id_id",
                schema: "core",
                table: "work_packages",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.CreateTable(
                name: "seed_runs",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seed_name = table.Column<string>(type: "text", nullable: false),
                    seed_version = table.Column<int>(type: "integer", nullable: false),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    applied_by = table.Column<Guid>(type: "uuid", nullable: true),
                    applied_rows = table.Column<int>(type: "integer", nullable: false),
                    skipped_customized = table.Column<int>(type: "integer", nullable: false),
                    summary = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_seed_runs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "work_package_cost_codes",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cost_code_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_package_cost_codes", x => x.id);
                    table.ForeignKey(
                        name: "fk_work_package_cost_codes_cost_codes_tenant_id_cost_code_id",
                        columns: x => new { x.tenant_id, x.cost_code_id },
                        principalSchema: "core",
                        principalTable: "cost_codes",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_work_package_cost_codes_work_packages_tenant_id_work_packag",
                        columns: x => new { x.tenant_id, x.work_package_id },
                        principalSchema: "core",
                        principalTable: "work_packages",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_work_packages_template_item_id",
                schema: "core",
                table: "work_packages",
                column: "template_item_id");

            migrationBuilder.CreateIndex(
                name: "ux_work_packages_template_item_zone",
                schema: "core",
                table: "work_packages",
                columns: new[] { "tenant_id", "project_id", "template_item_id", "zone_id" },
                unique: true,
                filter: "template_item_id IS NOT NULL")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_trades_tenant_id_secondary_unit_code",
                schema: "core",
                table: "trades",
                columns: new[] { "tenant_id", "secondary_unit_code" });

            migrationBuilder.CreateIndex(
                name: "ix_seed_runs_tenant_id_seed_name_seed_version",
                schema: "core",
                table: "seed_runs",
                columns: new[] { "tenant_id", "seed_name", "seed_version" });

            migrationBuilder.CreateIndex(
                name: "ix_work_package_cost_codes_tenant_id_cost_code_id",
                schema: "core",
                table: "work_package_cost_codes",
                columns: new[] { "tenant_id", "cost_code_id" });

            migrationBuilder.CreateIndex(
                name: "ux_work_package_cost_codes_tenant_wp_code",
                schema: "core",
                table: "work_package_cost_codes",
                columns: new[] { "tenant_id", "work_package_id", "cost_code_id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_trades_units_tenant_id_secondary_unit_code",
                schema: "core",
                table: "trades",
                columns: new[] { "tenant_id", "secondary_unit_code" },
                principalSchema: "core",
                principalTable: "units",
                principalColumns: new[] { "tenant_id", "code" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_work_packages_trade_template_items_template_item_id",
                schema: "core",
                table: "work_packages",
                column: "template_item_id",
                principalSchema: "core",
                principalTable: "trade_template_items",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.EnableTenantRowLevelSecurity("core", "work_package_cost_codes");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "seed_runs");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("core", "work_package_cost_codes");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "seed_runs");

            migrationBuilder.DropForeignKey(
                name: "fk_trades_units_tenant_id_secondary_unit_code",
                schema: "core",
                table: "trades");

            migrationBuilder.DropForeignKey(
                name: "fk_work_packages_trade_template_items_template_item_id",
                schema: "core",
                table: "work_packages");

            migrationBuilder.DropTable(
                name: "seed_runs",
                schema: "core");

            migrationBuilder.DropTable(
                name: "work_package_cost_codes",
                schema: "core");

            migrationBuilder.DropUniqueConstraint(
                name: "ak_work_packages_tenant_id_id",
                schema: "core",
                table: "work_packages");

            migrationBuilder.DropIndex(
                name: "ix_work_packages_template_item_id",
                schema: "core",
                table: "work_packages");

            migrationBuilder.DropIndex(
                name: "ux_work_packages_template_item_zone",
                schema: "core",
                table: "work_packages");

            migrationBuilder.DropIndex(
                name: "ix_trades_tenant_id_secondary_unit_code",
                schema: "core",
                table: "trades");

            migrationBuilder.DropColumn(
                name: "template_item_id",
                schema: "core",
                table: "work_packages");

            migrationBuilder.DropColumn(
                name: "is_time_related",
                schema: "core",
                table: "trades");

            migrationBuilder.DropColumn(
                name: "typical_measure_text",
                schema: "core",
                table: "trades");

            migrationBuilder.RenameColumn(
                name: "secondary_unit_code",
                schema: "core",
                table: "trades",
                newName: "second_unit_code");

            migrationBuilder.RenameColumn(
                name: "is_enabled",
                schema: "core",
                table: "trades",
                newName: "is_active");

            migrationBuilder.CreateIndex(
                name: "ix_trades_tenant_id_second_unit_code",
                schema: "core",
                table: "trades",
                columns: new[] { "tenant_id", "second_unit_code" });

            migrationBuilder.AddForeignKey(
                name: "fk_trades_units_tenant_id_second_unit_code",
                schema: "core",
                table: "trades",
                columns: new[] { "tenant_id", "second_unit_code" },
                principalSchema: "core",
                principalTable: "units",
                principalColumns: new[] { "tenant_id", "code" },
                onDelete: ReferentialAction.Restrict);
        }
    }
}
