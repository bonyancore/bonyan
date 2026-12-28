using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Enforces at the database level that at most one <c>active</c> template version exists per
    /// <c>(tenant_id, code, locale, channel)</c> scope (including global templates where
    /// <c>tenant_id IS NULL</c>). Additive and reversible; no table or column changes.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261228000000_EnforceSingleActiveNotificationTemplate")]
    public partial class EnforceSingleActiveNotificationTemplate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX IF NOT EXISTS ux_notification_templates_one_active
                    ON platform.notification_templates (tenant_id, code, locale, channel)
                    NULLS NOT DISTINCT
                    WHERE status = 'active';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP INDEX IF EXISTS platform.ux_notification_templates_one_active;
                """);
        }
    }
}
