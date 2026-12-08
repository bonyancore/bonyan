using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "material_categories",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    trade_id = table.Column<Guid>(type: "uuid", nullable: true),
                    default_cost_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                    default_unit_code = table.Column<string>(type: "text", nullable: true),
                    validity_days = table.Column<int>(type: "integer", nullable: false),
                    volatility_class = table.Column<string>(type: "text", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    seed_key = table.Column<string>(type: "text", nullable: true),
                    is_customized = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_material_categories", x => x.id);
                    table.UniqueConstraint("ak_material_categories_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_material_categories_validity_days", "validity_days >= 1");
                    table.CheckConstraint("ck_material_categories_volatility_class", "volatility_class IN ('high','medium','low')");
                    table.ForeignKey(
                        name: "fk_material_categories_cost_codes_tenant_id_default_cost_code_",
                        columns: x => new { x.tenant_id, x.default_cost_code_id },
                        principalSchema: "core",
                        principalTable: "cost_codes",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_material_categories_material_categories_tenant_id_parent_id",
                        columns: x => new { x.tenant_id, x.parent_id },
                        principalSchema: "core",
                        principalTable: "material_categories",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_material_categories_units_tenant_id_default_unit_code",
                        columns: x => new { x.tenant_id, x.default_unit_code },
                        principalSchema: "core",
                        principalTable: "units",
                        principalColumns: new[] { "tenant_id", "code" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "material_category_attributes",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attr_key = table.Column<string>(type: "text", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    data_type = table.Column<string>(type: "text", nullable: false),
                    unit_code = table.Column<string>(type: "text", nullable: true),
                    enum_values = table.Column<string>(type: "jsonb", nullable: true),
                    is_required = table.Column<bool>(type: "boolean", nullable: false),
                    is_matching_key = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_material_category_attributes", x => x.id);
                    table.CheckConstraint("ck_material_category_attributes_data_type", "data_type IN ('text','number','enum','bool')");
                    table.ForeignKey(
                        name: "fk_material_category_attributes_material_categories_tenant_id_",
                        columns: x => new { x.tenant_id, x.category_id },
                        principalSchema: "core",
                        principalTable: "material_categories",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_material_category_attributes_units_tenant_id_unit_code",
                        columns: x => new { x.tenant_id, x.unit_code },
                        principalSchema: "core",
                        principalTable: "units",
                        principalColumns: new[] { "tenant_id", "code" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "materials",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    spec_text_ar = table.Column<string>(type: "text", nullable: true),
                    spec_text_en = table.Column<string>(type: "text", nullable: true),
                    standard_ref = table.Column<string>(type: "text", nullable: true),
                    specs = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    base_unit_code = table.Column<string>(type: "text", nullable: false),
                    default_purchase_unit_code = table.Column<string>(type: "text", nullable: true),
                    trade_id = table.Column<Guid>(type: "uuid", nullable: true),
                    default_cost_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                    validity_days_override = table.Column<int>(type: "integer", nullable: true),
                    search_text = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    merged_into_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_standard = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_materials", x => x.id);
                    table.UniqueConstraint("ak_materials_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_materials_status", "status IN ('active','pending_review','inactive','merged')");
                    table.CheckConstraint("ck_materials_validity_days_override", "validity_days_override IS NULL OR validity_days_override >= 1");
                    table.ForeignKey(
                        name: "fk_materials_cost_codes_tenant_id_default_cost_code_id",
                        columns: x => new { x.tenant_id, x.default_cost_code_id },
                        principalSchema: "core",
                        principalTable: "cost_codes",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_materials_material_categories_tenant_id_category_id",
                        columns: x => new { x.tenant_id, x.category_id },
                        principalSchema: "core",
                        principalTable: "material_categories",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_materials_materials_tenant_id_merged_into_id",
                        columns: x => new { x.tenant_id, x.merged_into_id },
                        principalSchema: "core",
                        principalTable: "materials",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_materials_units_tenant_id_base_unit_code",
                        columns: x => new { x.tenant_id, x.base_unit_code },
                        principalSchema: "core",
                        principalTable: "units",
                        principalColumns: new[] { "tenant_id", "code" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_materials_units_tenant_id_default_purchase_unit_code",
                        columns: x => new { x.tenant_id, x.default_purchase_unit_code },
                        principalSchema: "core",
                        principalTable: "units",
                        principalColumns: new[] { "tenant_id", "code" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "material_aliases",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    alias_text = table.Column<string>(type: "text", nullable: false),
                    normalized_alias = table.Column<string>(type: "text", nullable: false),
                    supplier_party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_material_aliases", x => x.id);
                    table.ForeignKey(
                        name: "fk_material_aliases_materials_tenant_id_material_id",
                        columns: x => new { x.tenant_id, x.material_id },
                        principalSchema: "core",
                        principalTable: "materials",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_material_aliases_material",
                schema: "core",
                table: "material_aliases",
                column: "material_id");

            migrationBuilder.CreateIndex(
                name: "ix_material_aliases_tenant_id_material_id",
                schema: "core",
                table: "material_aliases",
                columns: new[] { "tenant_id", "material_id" });

            migrationBuilder.CreateIndex(
                name: "ix_material_categories_tenant_id_default_cost_code_id",
                schema: "core",
                table: "material_categories",
                columns: new[] { "tenant_id", "default_cost_code_id" });

            migrationBuilder.CreateIndex(
                name: "ix_material_categories_tenant_id_default_unit_code",
                schema: "core",
                table: "material_categories",
                columns: new[] { "tenant_id", "default_unit_code" });

            migrationBuilder.CreateIndex(
                name: "ix_material_categories_tenant_id_id",
                schema: "core",
                table: "material_categories",
                columns: new[] { "tenant_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_material_categories_tenant_id_parent_id",
                schema: "core",
                table: "material_categories",
                columns: new[] { "tenant_id", "parent_id" });

            migrationBuilder.CreateIndex(
                name: "ux_material_categories_tenant_code",
                schema: "core",
                table: "material_categories",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_material_category_attributes_tenant_id_unit_code",
                schema: "core",
                table: "material_category_attributes",
                columns: new[] { "tenant_id", "unit_code" });

            migrationBuilder.CreateIndex(
                name: "ux_material_category_attributes_key",
                schema: "core",
                table: "material_category_attributes",
                columns: new[] { "tenant_id", "category_id", "attr_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_materials_category_status",
                schema: "core",
                table: "materials",
                columns: new[] { "category_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_materials_merged_into",
                schema: "core",
                table: "materials",
                column: "merged_into_id");

            migrationBuilder.CreateIndex(
                name: "ix_materials_tenant_id_base_unit_code",
                schema: "core",
                table: "materials",
                columns: new[] { "tenant_id", "base_unit_code" });

            migrationBuilder.CreateIndex(
                name: "ix_materials_tenant_id_category_id",
                schema: "core",
                table: "materials",
                columns: new[] { "tenant_id", "category_id" });

            migrationBuilder.CreateIndex(
                name: "ix_materials_tenant_id_default_cost_code_id",
                schema: "core",
                table: "materials",
                columns: new[] { "tenant_id", "default_cost_code_id" });

            migrationBuilder.CreateIndex(
                name: "ix_materials_tenant_id_default_purchase_unit_code",
                schema: "core",
                table: "materials",
                columns: new[] { "tenant_id", "default_purchase_unit_code" });

            migrationBuilder.CreateIndex(
                name: "ix_materials_tenant_id_id",
                schema: "core",
                table: "materials",
                columns: new[] { "tenant_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_materials_tenant_id_merged_into_id",
                schema: "core",
                table: "materials",
                columns: new[] { "tenant_id", "merged_into_id" });

            migrationBuilder.CreateIndex(
                name: "ux_materials_tenant_code",
                schema: "core",
                table: "materials",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS pg_trgm;");
            // The plan lists (tenant_id, search_text); a uuid column has no gin operator class without btree_gin,
            // and tenant isolation is already enforced by RLS, so the index covers search_text only.
            migrationBuilder.Sql("CREATE INDEX ix_materials_search_text_trgm ON core.materials USING gin (search_text gin_trgm_ops);");
            // BR-COR-35: one alias per (normalised text, supplier); a null supplier means "global" and also counts as a value.
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_material_aliases_normalized ON core.material_aliases (tenant_id, normalized_alias, coalesce(supplier_party_id, '00000000-0000-0000-0000-000000000000'::uuid));");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "material_categories");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "material_category_attributes");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "materials");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "material_aliases");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("core", "material_aliases");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "materials");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "material_category_attributes");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "material_categories");
            migrationBuilder.Sql("DROP INDEX IF EXISTS core.ux_material_aliases_normalized;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS core.ix_materials_search_text_trgm;");

            migrationBuilder.DropTable(
                name: "material_aliases",
                schema: "core");

            migrationBuilder.DropTable(
                name: "material_category_attributes",
                schema: "core");

            migrationBuilder.DropTable(
                name: "materials",
                schema: "core");

            migrationBuilder.DropTable(
                name: "material_categories",
                schema: "core");
        }
    }
}
