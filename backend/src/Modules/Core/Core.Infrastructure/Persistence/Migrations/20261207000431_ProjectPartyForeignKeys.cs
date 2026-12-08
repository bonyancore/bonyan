using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProjectPartyForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_projects_consultant_party_id",
                schema: "core",
                table: "projects",
                column: "consultant_party_id");

            migrationBuilder.AddForeignKey(
                name: "fk_projects_client_party",
                schema: "core",
                table: "projects",
                column: "client_party_id",
                principalSchema: "core",
                principalTable: "parties",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_projects_consultant_party",
                schema: "core",
                table: "projects",
                column: "consultant_party_id",
                principalSchema: "core",
                principalTable: "parties",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_projects_client_party",
                schema: "core",
                table: "projects");

            migrationBuilder.DropForeignKey(
                name: "fk_projects_consultant_party",
                schema: "core",
                table: "projects");

            migrationBuilder.DropIndex(
                name: "ix_projects_consultant_party_id",
                schema: "core",
                table: "projects");
        }
    }
}
