using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPartyBlockHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "party_block_history",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    scope = table.Column<string>(type: "text", nullable: true),
                    reason_code = table.Column<string>(type: "text", nullable: true),
                    reason_text = table.Column<string>(type: "text", nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_party_block_history", x => x.id);
                    table.CheckConstraint("ck_party_block_history_action", "action IN ('block','unblock','request_block')");
                    table.ForeignKey(
                        name: "fk_party_block_history_parties_party_id",
                        column: x => x.party_id,
                        principalSchema: "core",
                        principalTable: "parties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_party_block_history_party_id",
                schema: "core",
                table: "party_block_history",
                column: "party_id");

            migrationBuilder.CreateIndex(
                name: "ix_party_block_history_tenant_id_party_id_at",
                schema: "core",
                table: "party_block_history",
                columns: new[] { "tenant_id", "party_id", "at" });

            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_block_history");

            // History is append-only: reject changes to existing rows.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION core.reject_party_block_history_mutation() RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'core.party_block_history is append-only; % is not permitted.', TG_OP;
                END;
                $$ LANGUAGE plpgsql;
                CREATE TRIGGER trg_party_block_history_append_only
                BEFORE UPDATE OR DELETE ON core.party_block_history
                FOR EACH ROW EXECUTE FUNCTION core.reject_party_block_history_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_party_block_history_append_only ON core.party_block_history;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS core.reject_party_block_history_mutation();");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "party_block_history");

            migrationBuilder.DropTable(
                name: "party_block_history",
                schema: "core");
        }
    }
}
