using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterialAlternativesAndAliasKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "alias_kind",
                schema: "core",
                table: "material_aliases",
                type: "text",
                nullable: false,
                defaultValue: "synonym");

            migrationBuilder.AddColumn<string>(
                name: "language",
                schema: "core",
                table: "material_aliases",
                type: "text",
                nullable: false,
                defaultValue: "mixed");

            migrationBuilder.CreateTable(
                name: "material_alternatives",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    alternative_material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_material_alternatives", x => x.id);
                    table.CheckConstraint("ck_material_alternatives_order", "material_id < alternative_material_id");
                    table.ForeignKey(
                        name: "fk_material_alternatives_materials_tenant_id_alternative_mater",
                        columns: x => new { x.tenant_id, x.alternative_material_id },
                        principalSchema: "core",
                        principalTable: "materials",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_material_alternatives_materials_tenant_id_material_id",
                        columns: x => new { x.tenant_id, x.material_id },
                        principalSchema: "core",
                        principalTable: "materials",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_material_alternatives_tenant_id_alternative_material_id",
                schema: "core",
                table: "material_alternatives",
                columns: new[] { "tenant_id", "alternative_material_id" });

            migrationBuilder.CreateIndex(
                name: "ux_material_alternatives_pair",
                schema: "core",
                table: "material_alternatives",
                columns: new[] { "tenant_id", "material_id", "alternative_material_id" },
                unique: true);

            migrationBuilder.EnableTenantRowLevelSecurity("core", "material_alternatives");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("core", "material_alternatives");

            migrationBuilder.DropTable(
                name: "material_alternatives",
                schema: "core");

            migrationBuilder.DropColumn(
                name: "alias_kind",
                schema: "core",
                table: "material_aliases");

            migrationBuilder.DropColumn(
                name: "language",
                schema: "core",
                table: "material_aliases");
        }
    }
}
