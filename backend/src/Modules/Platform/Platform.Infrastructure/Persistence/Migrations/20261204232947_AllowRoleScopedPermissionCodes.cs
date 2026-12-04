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
