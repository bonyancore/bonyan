using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCostCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cost_codes",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    level = table.Column<int>(type: "integer", nullable: false),
                    path = table.Column<string>(type: "text", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    trade_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category = table.Column<string>(type: "text", nullable: true),
                    is_postable = table.Column<bool>(type: "boolean", nullable: false),
                    default_unit_code = table.Column<string>(type: "text", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    seed_key = table.Column<string>(type: "text", nullable: true),
                    is_customized = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cost_codes", x => x.id);
                    table.UniqueConstraint("ak_cost_codes_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_cost_codes_category", "category IS NULL OR category IN ('material','labour','subcontract','equipment','other')");
                    table.CheckConstraint("ck_cost_codes_level", "level BETWEEN 1 AND 6");
                    table.CheckConstraint("ck_cost_codes_postable_needs_category", "NOT (is_postable AND category IS NULL)");
                    table.ForeignKey(
                        name: "fk_cost_codes_cost_codes_tenant_id_parent_id",
                        columns: x => new { x.tenant_id, x.parent_id },
                        principalSchema: "core",
                        principalTable: "cost_codes",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cost_codes_units_tenant_id_default_unit_code",
                        columns: x => new { x.tenant_id, x.default_unit_code },
                        principalSchema: "core",
                        principalTable: "units",
                        principalColumns: new[] { "tenant_id", "code" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cost_codes_seed_key",
                schema: "core",
                table: "cost_codes",
                column: "seed_key");

            migrationBuilder.CreateIndex(
                name: "ix_cost_codes_tenant_id_default_unit_code",
                schema: "core",
                table: "cost_codes",
                columns: new[] { "tenant_id", "default_unit_code" });

            migrationBuilder.CreateIndex(
                name: "ix_cost_codes_tenant_id_id",
                schema: "core",
                table: "cost_codes",
                columns: new[] { "tenant_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cost_codes_tenant_parent_sort",
                schema: "core",
                table: "cost_codes",
                columns: new[] { "tenant_id", "parent_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_cost_codes_tenant_path",
                schema: "core",
                table: "cost_codes",
                columns: new[] { "tenant_id", "path" })
                .Annotation("Npgsql:IndexOperators", new[] { null, "text_pattern_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_cost_codes_tenant_trade_category",
                schema: "core",
                table: "cost_codes",
                columns: new[] { "tenant_id", "trade_id", "category" });

            migrationBuilder.CreateIndex(
                name: "ux_cost_codes_tenant_code",
                schema: "core",
                table: "cost_codes",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.EnableTenantRowLevelSecurity("core", "cost_codes");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("core", "cost_codes");

            migrationBuilder.DropTable(
                name: "cost_codes",
                schema: "core");
        }
    }
}
