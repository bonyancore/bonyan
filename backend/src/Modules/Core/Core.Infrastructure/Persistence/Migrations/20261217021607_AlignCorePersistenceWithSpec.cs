using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AlignCorePersistenceWithSpec : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_zones_project_parent_sort",
                schema: "core",
                table: "zones");

            migrationBuilder.DropIndex(
                name: "ix_zones_project_path",
                schema: "core",
                table: "zones");

            migrationBuilder.DropIndex(
                name: "ix_work_packages_project_id_status",
                schema: "core",
                table: "work_packages");

            migrationBuilder.DropIndex(
                name: "ix_work_packages_project_id_trade_id",
                schema: "core",
                table: "work_packages");

            migrationBuilder.DropIndex(
                name: "ix_work_packages_responsible_user_id",
                schema: "core",
                table: "work_packages");

            migrationBuilder.DropIndex(
                name: "ix_projects_created_at_id",
                schema: "core",
                table: "projects");

            migrationBuilder.DropIndex(
                name: "ix_projects_status_planned_end_date",
                schema: "core",
                table: "projects");

            migrationBuilder.AddColumn<int>(
                name: "sort_order",
                schema: "core",
                table: "work_packages",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "contract_value_source",
                schema: "core",
                table: "projects",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_zones_project_parent_sort",
                schema: "core",
                table: "zones",
                columns: new[] { "tenant_id", "project_id", "parent_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_zones_project_path",
                schema: "core",
                table: "zones",
                columns: new[] { "tenant_id", "project_id", "path" })
                .Annotation("Npgsql:IndexOperators", new[] { null, null, "text_pattern_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_work_packages_tenant_id_project_id_status",
                schema: "core",
                table: "work_packages",
                columns: new[] { "tenant_id", "project_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_work_packages_tenant_id_project_id_trade_id",
                schema: "core",
                table: "work_packages",
                columns: new[] { "tenant_id", "project_id", "trade_id" });

            migrationBuilder.CreateIndex(
                name: "ix_work_packages_tenant_id_responsible_user_id",
                schema: "core",
                table: "work_packages",
                columns: new[] { "tenant_id", "responsible_user_id" });

            migrationBuilder.CreateIndex(
                name: "ux_work_package_cost_codes_tenant_wp_default",
                schema: "core",
                table: "work_package_cost_codes",
                columns: new[] { "tenant_id", "work_package_id" },
                unique: true,
                filter: "is_default = true");

            migrationBuilder.CreateIndex(
                name: "ix_projects_tenant_id_client_party_id",
                schema: "core",
                table: "projects",
                columns: new[] { "tenant_id", "client_party_id" });

            migrationBuilder.CreateIndex(
                name: "ix_projects_tenant_id_consultant_party_id",
                schema: "core",
                table: "projects",
                columns: new[] { "tenant_id", "consultant_party_id" });

            migrationBuilder.CreateIndex(
                name: "ix_projects_tenant_id_created_at_id",
                schema: "core",
                table: "projects",
                columns: new[] { "tenant_id", "created_at", "id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_projects_tenant_id_status_planned_end_date",
                schema: "core",
                table: "projects",
                columns: new[] { "tenant_id", "status", "planned_end_date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_zones_project_parent_sort",
                schema: "core",
                table: "zones");

            migrationBuilder.DropIndex(
                name: "ix_zones_project_path",
                schema: "core",
                table: "zones");

            migrationBuilder.DropIndex(
                name: "ix_work_packages_tenant_id_project_id_status",
                schema: "core",
                table: "work_packages");

            migrationBuilder.DropIndex(
                name: "ix_work_packages_tenant_id_project_id_trade_id",
                schema: "core",
                table: "work_packages");

            migrationBuilder.DropIndex(
                name: "ix_work_packages_tenant_id_responsible_user_id",
                schema: "core",
                table: "work_packages");

            migrationBuilder.DropIndex(
                name: "ux_work_package_cost_codes_tenant_wp_default",
                schema: "core",
                table: "work_package_cost_codes");

            migrationBuilder.DropIndex(
                name: "ix_projects_tenant_id_client_party_id",
                schema: "core",
                table: "projects");

            migrationBuilder.DropIndex(
                name: "ix_projects_tenant_id_consultant_party_id",
                schema: "core",
                table: "projects");

            migrationBuilder.DropIndex(
                name: "ix_projects_tenant_id_created_at_id",
                schema: "core",
                table: "projects");

            migrationBuilder.DropIndex(
                name: "ix_projects_tenant_id_status_planned_end_date",
                schema: "core",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "sort_order",
                schema: "core",
                table: "work_packages");

            migrationBuilder.DropColumn(
                name: "contract_value_source",
                schema: "core",
                table: "projects");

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
                name: "ix_work_packages_project_id_status",
                schema: "core",
                table: "work_packages",
                columns: new[] { "project_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_work_packages_project_id_trade_id",
                schema: "core",
                table: "work_packages",
                columns: new[] { "project_id", "trade_id" });

            migrationBuilder.CreateIndex(
                name: "ix_work_packages_responsible_user_id",
                schema: "core",
                table: "work_packages",
                column: "responsible_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_projects_created_at_id",
                schema: "core",
                table: "projects",
                columns: new[] { "created_at", "id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_projects_status_planned_end_date",
                schema: "core",
                table: "projects",
                columns: new[] { "status", "planned_end_date" });
        }
    }
}
