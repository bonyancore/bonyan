using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FixReturnNoteDraftNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropUniqueConstraint(
                name: "ak_return_notes_tenant_number",
                schema: "procurement",
                table: "return_notes");

            migrationBuilder.AlterColumn<string>(
                name: "return_number",
                schema: "procurement",
                table: "return_notes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.CreateIndex(
                name: "ix_return_notes_tenant_number",
                schema: "procurement",
                table: "return_notes",
                columns: new[] { "tenant_id", "return_number" },
                unique: true,
                filter: "return_number IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_return_notes_tenant_number",
                schema: "procurement",
                table: "return_notes");

            migrationBuilder.AlterColumn<string>(
                name: "return_number",
                schema: "procurement",
                table: "return_notes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "ak_return_notes_tenant_number",
                schema: "procurement",
                table: "return_notes",
                columns: new[] { "tenant_id", "return_number" });
        }
    }
}
