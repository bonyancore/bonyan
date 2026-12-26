using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSavedViews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "saved_views",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    module = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    view_key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    state_json = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    is_shared = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    row_version = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_saved_views", x => x.id);
                    table.CheckConstraint("ck_saved_views_module_nonempty", "char_length(btrim(module)) > 0");
                    table.CheckConstraint("ck_saved_views_name_nonempty", "char_length(btrim(name)) > 0");
                    table.CheckConstraint("ck_saved_views_state_object", "jsonb_typeof(state_json) = 'object'");
                    table.CheckConstraint("ck_saved_views_view_key_nonempty", "char_length(btrim(view_key)) > 0");
                    table.ForeignKey(
                        name: "fk_saved_views_users_tenant_id_user_id",
                        columns: x => new { x.tenant_id, x.user_id },
                        principalSchema: "platform",
                        principalTable: "users",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_saved_views_tenant_user_scope",
                schema: "platform",
                table: "saved_views",
                columns: new[] { "tenant_id", "user_id", "module", "view_key" });

            migrationBuilder.CreateIndex(
                name: "ix_saved_views_tenant_shared_scope",
                schema: "platform",
                table: "saved_views",
                columns: new[] { "tenant_id", "module", "view_key" },
                filter: "is_shared = true");

            migrationBuilder.CreateIndex(
                name: "ux_saved_views_user_default",
                schema: "platform",
                table: "saved_views",
                columns: new[] { "tenant_id", "user_id", "module", "view_key" },
                unique: true,
                filter: "is_default = true");

            migrationBuilder.EnableTenantRowLevelSecurity("platform", "saved_views");

            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'app') THEN
                        GRANT USAGE ON SCHEMA platform TO app;
                        GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.saved_views TO app;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("platform", "saved_views");

            migrationBuilder.DropTable(
                name: "saved_views",
                schema: "platform");
        }
    }
}
