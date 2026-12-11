using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterialMergeJournal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "material_merge_journal",
                schema: "core",
                columns: table => new
                {
                    merge_log_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    undone_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    undone_by = table.Column<Guid>(type: "uuid", nullable: true),
                    undo_reason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_material_merge_journal", x => x.merge_log_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_material_merge_journal_tenant_id",
                schema: "core",
                table: "material_merge_journal",
                column: "tenant_id");

            migrationBuilder.EnableTenantRowLevelSecurity("core", "material_merge_journal");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("core", "material_merge_journal");

            migrationBuilder.DropTable(
                name: "material_merge_journal",
                schema: "core");
        }
    }
}
