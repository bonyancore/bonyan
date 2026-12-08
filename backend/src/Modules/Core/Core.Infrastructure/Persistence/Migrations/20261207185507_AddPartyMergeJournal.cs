using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPartyMergeJournal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "party_merge_journal",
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
                    table.PrimaryKey("pk_party_merge_journal", x => x.merge_log_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_party_merge_journal_tenant_id",
                schema: "core",
                table: "party_merge_journal",
                column: "tenant_id");

            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_merge_journal");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("core", "party_merge_journal");

            migrationBuilder.DropTable(
                name: "party_merge_journal",
                schema: "core");
        }
    }
}
