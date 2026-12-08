using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cost.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVerifiedProgressPoints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wp_progress_points",
                schema: "cost",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    activity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    progress_record_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    as_of_date = table.Column<DateOnly>(type: "date", nullable: false),
                    percentage = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supersedes_progress_record_id = table.Column<Guid>(type: "uuid", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wp_progress_points", x => x.id);
                    table.CheckConstraint("ck_wp_progress_points_percentage", "percentage BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_wp_progress_points_version", "version >= 1");
                });

            migrationBuilder.CreateIndex(
                name: "ix_wp_progress_points_tenant_wp_as_of_date",
                schema: "cost",
                table: "wp_progress_points",
                columns: new[] { "tenant_id", "work_package_id", "as_of_date" });

            migrationBuilder.CreateIndex(
                name: "ux_wp_progress_points_tenant_event",
                schema: "cost",
                table: "wp_progress_points",
                columns: new[] { "tenant_id", "event_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_wp_progress_points_tenant_record_version",
                schema: "cost",
                table: "wp_progress_points",
                columns: new[] { "tenant_id", "progress_record_id", "version" },
                unique: true);
            migrationBuilder.EnableTenantRowLevelSecurity("cost", "wp_progress_points");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("cost", "wp_progress_points");
            migrationBuilder.DropTable(
                name: "wp_progress_points",
                schema: "cost");
        }
    }
}

