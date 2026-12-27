using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cash.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// CSH-208: idempotency table for scheduled Cash alerts (forced tenant RLS + grants for app).
    /// The AR/EN notification templates live in the Platform template migration.
    /// </summary>
    public partial class AddCashScheduledAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "scheduled_alert_deliveries",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    alert_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    alert_date = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scheduled_alert_deliveries", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_scheduled_alert_deliveries_tenant_date",
                schema: "cash",
                table: "scheduled_alert_deliveries",
                columns: new[] { "tenant_id", "alert_date" });

            migrationBuilder.CreateIndex(
                name: "ux_scheduled_alert_deliveries_tenant_type_entity_date",
                schema: "cash",
                table: "scheduled_alert_deliveries",
                columns: new[] { "tenant_id", "alert_type", "entity_id", "alert_date" },
                unique: true);

            migrationBuilder.EnableTenantRowLevelSecurity("cash", "scheduled_alert_deliveries");

            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT FROM pg_roles WHERE rolname = 'app') THEN
                        GRANT SELECT, INSERT, UPDATE, DELETE ON cash.scheduled_alert_deliveries TO app;
                    END IF;
                END $$;
                """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("cash", "scheduled_alert_deliveries");

            migrationBuilder.DropTable(
                name: "scheduled_alert_deliveries",
                schema: "cash");
        }
    }
}
