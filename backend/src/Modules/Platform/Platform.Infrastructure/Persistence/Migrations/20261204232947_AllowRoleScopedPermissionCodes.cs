using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowRoleScopedPermissionCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_permissions_code_format",
                schema: "platform",
                table: "permissions");

            migrationBuilder.AddCheckConstraint(
                name: "ck_permissions_code_format",
                schema: "platform",
                table: "permissions",
                sql: "code ~ '^[a-z_]+(\\.[a-z_]+){2,3}$'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The narrower constraint cannot hold role-scoped (four-segment) codes, so a downgrade
            // that meets one is refused instead of failing halfway through with a bare 23514 — or,
            // worse, silently deleting permission rows and the role grants that point at them.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM platform.permissions
                        WHERE code ~ '^[a-z_]+(\.[a-z_]+){3}$')
                    THEN
                        RAISE EXCEPTION
                            'Cannot downgrade AllowRoleScopedPermissionCodes: role-scoped permission codes exist. Remove them (and their grants) first.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_permissions_code_format",
                schema: "platform",
                table: "permissions");

            migrationBuilder.AddCheckConstraint(
                name: "ck_permissions_code_format",
                schema: "platform",
                table: "permissions",
                sql: "code ~ '^[a-z_]+\\.[a-z_]+\\.[a-z_]+$'");
        }
    }
}
