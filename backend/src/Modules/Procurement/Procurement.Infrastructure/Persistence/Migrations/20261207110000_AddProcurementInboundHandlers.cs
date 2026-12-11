using Construction.Persistence.Migrations;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ProcurementDbContext))]
[Migration("20261207110000_AddProcurementInboundHandlers")]
public partial class AddProcurementInboundHandlers : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "origin", schema: "procurement", table: "purchase_requests",
            type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "manual");
        migrationBuilder.AddColumn<Guid>(
            name: "site_request_id", schema: "procurement", table: "purchase_requests",
            type: "uuid", nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "confirmed_by", schema: "procurement", table: "purchase_requests",
            type: "uuid", nullable: true);
        migrationBuilder.AddColumn<bool>(
            name: "is_duplicate", schema: "procurement", table: "purchase_requests",
            type: "boolean", nullable: false, defaultValue: false);

        migrationBuilder.AddCheckConstraint(
            name: "ck_purchase_requests_origin", schema: "procurement", table: "purchase_requests",
            sql: "origin IN ('manual', 'site_request')");
        migrationBuilder.CreateIndex(
            name: "ux_purchase_requests_tenant_site_request", schema: "procurement", table: "purchase_requests",
            columns: new[] { "tenant_id", "site_request_id" }, unique: true,
            filter: "site_request_id IS NOT NULL");

        migrationBuilder.DropForeignKey(
            name: "fk_purchase_request_lines_purchase_request_lines_tenant_id_pur",
            schema: "procurement", table: "purchase_request_lines");
        migrationBuilder.DropIndex(
            name: "ix_purchase_request_lines_tenant_id_purchase_request_id_duplic",
            schema: "procurement", table: "purchase_request_lines");
        migrationBuilder.AddUniqueConstraint(
            name: "ak_purchase_request_lines_tenant_id_id", schema: "procurement", table: "purchase_request_lines",
            columns: new[] { "tenant_id", "id" });
        migrationBuilder.CreateIndex(
            name: "ix_purchase_request_lines_tenant_work_package_created", schema: "procurement", table: "purchase_request_lines",
            columns: new[] { "tenant_id", "work_package_id", "created_at" });
        migrationBuilder.CreateIndex(
            name: "ix_purchase_request_lines_tenant_duplicate_of_item", schema: "procurement", table: "purchase_request_lines",
            columns: new[] { "tenant_id", "duplicate_of_item_id" });
        migrationBuilder.AddForeignKey(
            name: "fk_purchase_request_lines_duplicate_source", schema: "procurement", table: "purchase_request_lines",
            columns: new[] { "tenant_id", "duplicate_of_item_id" },
            principalSchema: "procurement", principalTable: "purchase_request_lines",
            principalColumns: new[] { "tenant_id", "id" }, onDelete: ReferentialAction.Restrict);

        migrationBuilder.CreateTable(
            name: "rm_work_packages", schema: "procurement",
            columns: table => new
            {
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                work_package_id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                trade_id = table.Column<Guid>(type: "uuid", nullable: false),
                zone_id = table.Column<Guid>(type: "uuid", nullable: true),
                code = table.Column<string>(type: "text", nullable: false),
                name_ar = table.Column<string>(type: "text", nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                progress_method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                is_time_related = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table => table.PrimaryKey("pk_rm_work_packages", x => new { x.tenant_id, x.work_package_id }));

        migrationBuilder.CreateIndex(
            name: "ix_procurement_rm_work_packages_tenant_project_code", schema: "procurement", table: "rm_work_packages",
            columns: new[] { "tenant_id", "project_id", "code" });
        migrationBuilder.EnableTenantRowLevelSecurity("procurement", "rm_work_packages");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableTenantRowLevelSecurity("procurement", "rm_work_packages");
        migrationBuilder.DropTable(name: "rm_work_packages", schema: "procurement");

        migrationBuilder.DropForeignKey(
            name: "fk_purchase_request_lines_duplicate_source",
            schema: "procurement", table: "purchase_request_lines");
        migrationBuilder.DropIndex(
            name: "ix_purchase_request_lines_tenant_work_package_created",
            schema: "procurement", table: "purchase_request_lines");
        migrationBuilder.DropIndex(
            name: "ix_purchase_request_lines_tenant_duplicate_of_item",
            schema: "procurement", table: "purchase_request_lines");
        migrationBuilder.DropUniqueConstraint(
            name: "ak_purchase_request_lines_tenant_id_id", schema: "procurement", table: "purchase_request_lines");
        migrationBuilder.CreateIndex(
            name: "ix_purchase_request_lines_tenant_id_purchase_request_id_duplic",
            schema: "procurement", table: "purchase_request_lines",
            columns: new[] { "tenant_id", "purchase_request_id", "duplicate_of_item_id" });
        migrationBuilder.AddForeignKey(
            name: "fk_purchase_request_lines_purchase_request_lines_tenant_id_pur",
            schema: "procurement", table: "purchase_request_lines",
            columns: new[] { "tenant_id", "purchase_request_id", "duplicate_of_item_id" },
            principalSchema: "procurement", principalTable: "purchase_request_lines",
            principalColumns: new[] { "tenant_id", "purchase_request_id", "id" }, onDelete: ReferentialAction.Restrict);

        migrationBuilder.DropIndex(
            name: "ux_purchase_requests_tenant_site_request", schema: "procurement", table: "purchase_requests");
        migrationBuilder.DropCheckConstraint(
            name: "ck_purchase_requests_origin", schema: "procurement", table: "purchase_requests");
        migrationBuilder.DropColumn(name: "origin", schema: "procurement", table: "purchase_requests");
        migrationBuilder.DropColumn(name: "site_request_id", schema: "procurement", table: "purchase_requests");
        migrationBuilder.DropColumn(name: "confirmed_by", schema: "procurement", table: "purchase_requests");
        migrationBuilder.DropColumn(name: "is_duplicate", schema: "procurement", table: "purchase_requests");
    }
}
