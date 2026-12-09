using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkPackageDefaultCostCodeAndPartyScopes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_default",
                schema: "core",
                table: "work_package_cost_codes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "party_scopes",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    trade_id = table.Column<Guid>(type: "uuid", nullable: true),
                    material_category_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_party_scopes", x => x.id);
                    table.CheckConstraint("ck_party_scopes_one_target", "(trade_id IS NULL) <> (material_category_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_party_scopes_parties_party_id",
                        column: x => x.party_id,
                        principalSchema: "core",
                        principalTable: "parties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_party_scopes_trades_trade_id",
                        column: x => x.trade_id,
                        principalSchema: "core",
                        principalTable: "trades",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_party_scopes_party_id",
                schema: "core",
                table: "party_scopes",
                column: "party_id");

            migrationBuilder.CreateIndex(
                name: "ix_party_scopes_tenant_id_party_id_trade_id_material_category_",
                schema: "core",
                table: "party_scopes",
                columns: new[] { "tenant_id", "party_id", "trade_id", "material_category_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_party_scopes_trade_id",
                schema: "core",
                table: "party_scopes",
                column: "trade_id");

            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_scopes");

            // The seeder stored paths that repeated every dotted segment ("07.07.M.07.M.010"); the code is
            // the path. Forced row-level security would hide every row from the owner, so lift it for this.
            migrationBuilder.Sql("""
                ALTER TABLE core.cost_codes NO FORCE ROW LEVEL SECURITY;
                UPDATE core.cost_codes SET path = code WHERE seed_key LIKE 'cost_code:%' AND path <> code;
                ALTER TABLE core.cost_codes FORCE ROW LEVEL SECURITY;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("core", "party_scopes");

            migrationBuilder.DropTable(
                name: "party_scopes",
                schema: "core");

            migrationBuilder.DropColumn(
                name: "is_default",
                schema: "core",
                table: "work_package_cost_codes");
        }
    }
}
