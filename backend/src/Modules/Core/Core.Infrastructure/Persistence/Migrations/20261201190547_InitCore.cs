using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitCore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "core");

            migrationBuilder.CreateTable(
                name: "projects",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: true),
                    project_type = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    contract_currency = table.Column<string>(type: "text", nullable: false),
                    client_party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    planned_start_date = table.Column<DateOnly>(type: "date", nullable: true),
                    planned_end_date = table.Column<DateOnly>(type: "date", nullable: true),
                    actual_start_date = table.Column<DateOnly>(type: "date", nullable: true),
                    origin_type = table.Column<string>(type: "text", nullable: false),
                    origin_id = table.Column<Guid>(type: "uuid", nullable: true),
                    hold_reason = table.Column<string>(type: "text", nullable: true),
                    activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    actual_end_date = table.Column<DateOnly>(type: "date", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    close_reason = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_projects", x => x.id);
                    table.UniqueConstraint("ak_projects_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_projects_origin_type", "origin_type IN ('manual','tender','import')");
                    table.CheckConstraint("ck_projects_planned_dates", "planned_end_date IS NULL OR planned_start_date IS NULL OR planned_end_date >= planned_start_date");
                    table.CheckConstraint("ck_projects_project_type", "project_type IN ('residential','commercial','infrastructure','fit_out','industrial','mixed')");
                    table.CheckConstraint("ck_projects_status", "status IN ('draft','setup','active','on_hold','closing','closed','cancelled')");
                });

            migrationBuilder.CreateTable(
                name: "work_packages",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    trade_id = table.Column<Guid>(type: "uuid", nullable: false),
                    zone_id = table.Column<Guid>(type: "uuid", nullable: true),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    code = table.Column<string>(type: "text", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    progress_method = table.Column<string>(type: "text", nullable: false),
                    default_unit_code = table.Column<string>(type: "text", nullable: true),
                    is_time_related = table.Column<bool>(type: "boolean", nullable: false),
                    responsible_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_packages", x => x.id);
                    table.CheckConstraint("ck_work_packages_progress_method", "progress_method IN ('quantity','stage','milestone')");
                    table.CheckConstraint("ck_work_packages_status", "status IN ('planned','active','on_hold','completed','archived')");
                    table.ForeignKey(
                        name: "fk_work_packages_projects_tenant_id_project_id",
                        columns: x => new { x.tenant_id, x.project_id },
                        principalSchema: "core",
                        principalTable: "projects",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_work_packages_work_packages_parent_id",
                        column: x => x.parent_id,
                        principalSchema: "core",
                        principalTable: "work_packages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.EnableTenantRowLevelSecurity("core", "projects");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "work_packages");

            migrationBuilder.CreateIndex(
                name: "ix_projects_client_party_id",
                schema: "core",
                table: "projects",
                column: "client_party_id");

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

            migrationBuilder.CreateIndex(
                name: "ix_projects_tenant_id_code",
                schema: "core",
                table: "projects",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_projects_tenant_id_id",
                schema: "core",
                table: "projects",
                columns: new[] { "tenant_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_projects_tenant_id_origin_type_origin_id",
                schema: "core",
                table: "projects",
                columns: new[] { "tenant_id", "origin_type", "origin_id" },
                unique: true,
                filter: "origin_type <> 'manual'");

            migrationBuilder.CreateIndex(
                name: "ix_work_packages_parent_id",
                schema: "core",
                table: "work_packages",
                column: "parent_id");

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
                name: "ix_work_packages_tenant_id_id",
                schema: "core",
                table: "work_packages",
                columns: new[] { "tenant_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_work_packages_tenant_id_project_id_code",
                schema: "core",
                table: "work_packages",
                columns: new[] { "tenant_id", "project_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_work_packages_tenant_id_project_id_trade_id_zone_id",
                schema: "core",
                table: "work_packages",
                columns: new[] { "tenant_id", "project_id", "trade_id", "zone_id" },
                unique: true,
                filter: "parent_id IS NULL AND status <> 'archived'")
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("core", "work_packages");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "projects");

            migrationBuilder.DropTable(
                name: "work_packages",
                schema: "core");

            migrationBuilder.DropTable(
                name: "projects",
                schema: "core");
        }
    }
}
