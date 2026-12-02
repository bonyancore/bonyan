using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddZones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "zones",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    code = table.Column<string>(type: "text", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: true),
                    zone_type = table.Column<string>(type: "text", nullable: false),
                    level_no = table.Column<int>(type: "integer", nullable: true),
                    gross_area_m2 = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    path = table.Column<string>(type: "text", nullable: false),
                    depth = table.Column<int>(type: "integer", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zones", x => x.id);
                    table.CheckConstraint("ck_zones_depth", "depth BETWEEN 1 AND 5");
                    table.CheckConstraint("ck_zones_status", "status IN ('active', 'archived')");
                    table.CheckConstraint("ck_zones_zone_type", "zone_type IN ('phase', 'building', 'floor', 'area', 'unit', 'external')");
                    table.ForeignKey(
                        name: "fk_zones_projects_tenant_id_project_id",
                        columns: x => new { x.tenant_id, x.project_id },
                        principalSchema: "core",
                        principalTable: "projects",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_zones_zones_parent_id",
                        column: x => x.parent_id,
                        principalSchema: "core",
                        principalTable: "zones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.EnableTenantRowLevelSecurity("core", "zones");

            migrationBuilder.CreateIndex(
                name: "ix_work_packages_zone_id",
                schema: "core",
                table: "work_packages",
                column: "zone_id");

            migrationBuilder.CreateIndex(
                name: "ix_zones_parent_id",
                schema: "core",
                table: "zones",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ix_zones_project_parent_sort",
                schema: "core",
                table: "zones",
                columns: new[] { "project_id", "parent_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_zones_project_path",
                schema: "core",
                table: "zones",
                columns: new[] { "project_id", "path" })
                .Annotation("Npgsql:IndexOperators", new[] { null, "text_pattern_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_zones_tenant_id_id",
                schema: "core",
                table: "zones",
                columns: new[] { "tenant_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_zones_tenant_project_code",
                schema: "core",
                table: "zones",
                columns: new[] { "tenant_id", "project_id", "code" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_work_packages_zones_zone_id",
                schema: "core",
                table: "work_packages",
                column: "zone_id",
                principalSchema: "core",
                principalTable: "zones",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_work_packages_zones_zone_id",
                schema: "core",
                table: "work_packages");

            migrationBuilder.DisableTenantRowLevelSecurity("core", "zones");

            migrationBuilder.DropTable(
                name: "zones",
                schema: "core");

            migrationBuilder.DropIndex(
                name: "ix_work_packages_zone_id",
                schema: "core",
                table: "work_packages");
        }
    }
}
