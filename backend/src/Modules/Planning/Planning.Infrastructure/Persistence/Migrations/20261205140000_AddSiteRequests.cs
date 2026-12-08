using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Planning.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlanningDbContext))]
[Migration("20261205140000_AddSiteRequests")]
public sealed class AddSiteRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("site_requests", schema: PlanningDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                work_package_id = table.Column<Guid>(type: "uuid", nullable: false),
                activity_id = table.Column<Guid>(type: "uuid", nullable: true),
                zone_id = table.Column<Guid>(type: "uuid", nullable: true),
                client_request_id = table.Column<Guid>(type: "uuid", nullable: false),
                request_no = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                confirmed_by = table.Column<Guid>(type: "uuid", nullable: true),
                needed_by_date = table.Column<DateOnly>(type: "date", nullable: false),
                request_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                priority = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                decision_note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                changes_json = table.Column<string>(type: "jsonb", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            }, constraints: table =>
            {
                table.PrimaryKey("pk_site_requests", x => x.id);
                table.UniqueConstraint("ak_site_requests_tenant_id_project", x => new { x.tenant_id, x.id, x.project_id });
                table.CheckConstraint("ck_site_request_status", "status IN ('draft','submitted','confirmed','rejected','returned','cancelled')");
                table.CheckConstraint("ck_site_request_type", "request_type IN ('material','equipment','labour')");
                table.ForeignKey("fk_site_requests_project", x => new { x.tenant_id, x.project_id }, principalSchema: "core", principalTable: "projects", principalColumns: new[] { "tenant_id", "id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("fk_site_requests_wp", x => new { x.tenant_id, x.work_package_id }, principalSchema: "core", principalTable: "work_packages", principalColumns: new[] { "tenant_id", "id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("fk_site_requests_activity", x => new { x.tenant_id, x.activity_id, x.project_id }, principalSchema: PlanningDbContext.Schema, principalTable: "activities", principalColumns: new[] { "tenant_id", "id", "project_id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("fk_site_requests_zone", x => new { x.tenant_id, x.zone_id }, principalSchema: "core", principalTable: "zones", principalColumns: new[] { "tenant_id", "id" }, onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateTable("site_request_lines", schema: PlanningDbContext.Schema,
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                site_request_id = table.Column<Guid>(type: "uuid", nullable: false),
                line_no = table.Column<int>(type: "integer", nullable: false),
                cost_code_id = table.Column<Guid>(type: "uuid", nullable: false),
                material_id = table.Column<Guid>(type: "uuid", nullable: true),
                item_description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                quantity = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                estimated_unit_price = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                unit_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                needed_by_date = table.Column<DateOnly>(type: "date", nullable: false)
            }, constraints: table =>
            {
                table.PrimaryKey("pk_site_request_lines", x => x.id);
                table.CheckConstraint("ck_site_request_line_quantity", "quantity >= 0 AND estimated_unit_price > 0");
                table.ForeignKey("fk_site_request_lines_request", x => new { x.tenant_id, x.site_request_id, x.project_id },
                    principalSchema: PlanningDbContext.Schema, principalTable: "site_requests", principalColumns: new[] { "tenant_id", "id", "project_id" }, onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("ix_site_requests_tenant_id_client_request_id", "site_requests", ["tenant_id", "client_request_id"], schema: PlanningDbContext.Schema, unique: true);
        migrationBuilder.CreateIndex("ix_site_requests_tenant_id_request_no", "site_requests", ["tenant_id", "request_no"], schema: PlanningDbContext.Schema, unique: true);
        migrationBuilder.CreateIndex("ix_site_requests_tenant_id_project_id_status", "site_requests", ["tenant_id", "project_id", "status"], schema: PlanningDbContext.Schema);
        migrationBuilder.CreateIndex("ix_site_request_lines_tenant_id_site_request_id", "site_request_lines", ["tenant_id", "site_request_id"], schema: PlanningDbContext.Schema);
        migrationBuilder.CreateIndex("ux_site_request_lines_request_number", "site_request_lines", ["tenant_id", "site_request_id", "line_no"], schema: PlanningDbContext.Schema, unique: true);
        migrationBuilder.EnableTenantRowLevelSecurity(PlanningDbContext.Schema, "site_requests");
        migrationBuilder.EnableTenantRowLevelSecurity(PlanningDbContext.Schema, "site_request_lines");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableTenantRowLevelSecurity(PlanningDbContext.Schema, "site_request_lines");
        migrationBuilder.DisableTenantRowLevelSecurity(PlanningDbContext.Schema, "site_requests");
        migrationBuilder.DropTable("site_request_lines", PlanningDbContext.Schema);
        migrationBuilder.DropTable("site_requests", PlanningDbContext.Schema);
    }
}
