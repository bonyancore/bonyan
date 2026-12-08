using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowQualifiedPermissionCodes : Migration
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
                sql: "code ~ '^[a-z_]+\\.[a-z_]+\\.[a-z_]+(\\.[a-z_]+)*$'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_permissions_code_format",
                schema: "platform",
                table: "permissions");

            // The strict three-segment constraint cannot be restored while qualified (four-or-more
            // segment) codes are still seeded, so remove those rows and their grants first. Rolling
            // this migration back means the qualified codes go with it.
            migrationBuilder.Sql("""
                DELETE FROM platform.role_permissions rp
                USING platform.permissions p
                WHERE rp.permission_id = p.id
                  AND array_length(string_to_array(p.code, '.'), 1) > 3;

                DELETE FROM platform.permissions
                WHERE array_length(string_to_array(code, '.'), 1) > 3;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "ck_permissions_code_format",
                schema: "platform",
                table: "permissions",
                sql: "code ~ '^[a-z_]+\\.[a-z_]+\\.[a-z_]+$'");
        }
    }
}
