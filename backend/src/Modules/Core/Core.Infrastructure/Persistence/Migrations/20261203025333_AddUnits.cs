using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUnits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "units",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    symbol_ar = table.Column<string>(type: "text", nullable: true),
                    symbol_en = table.Column<string>(type: "text", nullable: true),
                    dimension = table.Column<string>(type: "text", nullable: false),
                    base_unit_code = table.Column<string>(type: "text", nullable: true),
                    to_base_factor = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: true),
                    quantity_decimals = table.Column<int>(type: "integer", nullable: false),
                    is_system = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_units", x => x.id);
                    table.UniqueConstraint("ak_units_tenant_id_code", x => new { x.tenant_id, x.code });
                    table.CheckConstraint("ck_units_base_unit_requires_factor", "base_unit_code IS NULL OR to_base_factor IS NOT NULL");
                    table.CheckConstraint("ck_units_dimension", "dimension IN ('length','area','volume','mass','count','time','lump','power','other')");
                    table.CheckConstraint("ck_units_quantity_decimals", "quantity_decimals >= 0");
                    table.CheckConstraint("ck_units_to_base_factor", "to_base_factor IS NULL OR to_base_factor > 0");
                    table.ForeignKey(
                        name: "fk_units_units_tenant_id_base_unit_code",
                        columns: x => new { x.tenant_id, x.base_unit_code },
                        principalSchema: "core",
                        principalTable: "units",
                        principalColumns: new[] { "tenant_id", "code" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "unit_conversions",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_unit_code = table.Column<string>(type: "text", nullable: false),
                    to_unit_code = table.Column<string>(type: "text", nullable: false),
                    factor = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "text", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_unit_conversions", x => x.id);
                    table.CheckConstraint("ck_unit_conversions_different", "from_unit_code <> to_unit_code");
                    table.CheckConstraint("ck_unit_conversions_factor", "factor > 0");
                    table.CheckConstraint("ck_unit_conversions_kind", "kind IN ('pack', 'density', 'cross')");
                    table.ForeignKey(
                        name: "fk_unit_conversions_units_tenant_id_from_unit_code",
                        columns: x => new { x.tenant_id, x.from_unit_code },
                        principalSchema: "core",
                        principalTable: "units",
                        principalColumns: new[] { "tenant_id", "code" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_unit_conversions_units_tenant_id_to_unit_code",
                        columns: x => new { x.tenant_id, x.to_unit_code },
                        principalSchema: "core",
                        principalTable: "units",
                        principalColumns: new[] { "tenant_id", "code" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_unit_conversions_material",
                schema: "core",
                table: "unit_conversions",
                column: "material_id");

            migrationBuilder.CreateIndex(
                name: "ix_unit_conversions_tenant_id_to_unit_code",
                schema: "core",
                table: "unit_conversions",
                columns: new[] { "tenant_id", "to_unit_code" });

            migrationBuilder.CreateIndex(
                name: "ux_unit_conversions_pair",
                schema: "core",
                table: "unit_conversions",
                columns: new[] { "tenant_id", "from_unit_code", "to_unit_code", "material_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_units_tenant_dimension_sort",
                schema: "core",
                table: "units",
                columns: new[] { "tenant_id", "dimension", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_units_tenant_id_base_unit_code",
                schema: "core",
                table: "units",
                columns: new[] { "tenant_id", "base_unit_code" });

            migrationBuilder.CreateIndex(
                name: "ix_units_tenant_id_id",
                schema: "core",
                table: "units",
                columns: new[] { "tenant_id", "id" },
                unique: true);

            migrationBuilder.EnableTenantRowLevelSecurity("core", "units");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "unit_conversions");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("core", "unit_conversions");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "units");

            migrationBuilder.DropTable(
                name: "unit_conversions",
                schema: "core");

            migrationBuilder.DropTable(
                name: "units",
                schema: "core");
        }
    }
}
