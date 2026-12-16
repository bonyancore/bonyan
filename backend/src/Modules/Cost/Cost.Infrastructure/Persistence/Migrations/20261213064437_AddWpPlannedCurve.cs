using Construction.Persistence.Migrations;
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cost.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWpPlannedCurve : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wp_planned_curve",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    baseline_id = table.Column<Guid>(type: "uuid", nullable: false),
                    baseline_version = table.Column<int>(type: "integer", nullable: false),
                    point_date = table.Column<DateOnly>(type: "date", nullable: false),
                    planned_pct = table.Column<decimal>(type: "numeric(7,4)", nullable: false),
                    is_current = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wp_planned_curve", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_wp_planned_curve_tenant_id_baseline_id_work_package_id_poin",
                schema: "cost",
                table: "wp_planned_curve",
                columns: new[] { "tenant_id", "baseline_id", "work_package_id", "point_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wp_planned_curve_tenant_id_project_id_is_current",
                schema: "cost",
                table: "wp_planned_curve",
                columns: new[] { "tenant_id", "project_id", "is_current" });

            migrationBuilder.EnableTenantRowLevelSecurity(CostDbContext.Schema, "wp_planned_curve");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity(CostDbContext.Schema, "wp_planned_curve");

            migrationBuilder.DropTable(
                name: "wp_planned_curve",
                schema: "cost");
        }
    }
}
