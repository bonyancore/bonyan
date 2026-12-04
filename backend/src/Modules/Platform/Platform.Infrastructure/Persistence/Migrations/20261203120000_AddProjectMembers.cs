using System;
using Construction.Persistence.Migrations;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// PLT-108: Creates <c>platform.project_members</c> with tenant RLS, composite user FKs,
    /// conditional cross-schema composite FK to <c>core.projects(tenant_id, id)</c> (Spec 01 §4.3, 00 §5.4),
    /// hot-path partial index, and least-privilege <c>app</c> role grants.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261203120000_AddProjectMembers")]
    public partial class AddProjectMembers : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "project_members",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_codes = table.Column<string[]>(type: "text[]", nullable: false, defaultValueSql: "'{}'::text[]"),
                    limits = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    can_see_costs = table.Column<bool>(type: "boolean", nullable: true),
                    added_by = table.Column<Guid>(type: "uuid", nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_on = table.Column<DateOnly>(type: "date", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_members", x => x.id);
                    table.ForeignKey(
                        name: "fk_project_members_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "platform",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_project_members_users_tenant_id_user_id",
                        columns: x => new { x.tenant_id, x.user_id },
                        principalSchema: "platform",
                        principalTable: "users",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_project_members_users_tenant_id_added_by",
                        columns: x => new { x.tenant_id, x.added_by },
                        principalSchema: "platform",
                        principalTable: "users",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "uq_project_members_tenant_project_user",
                schema: "platform",
                table: "project_members",
                columns: new[] { "tenant_id", "project_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_project_members_tenant_user_active",
                schema: "platform",
                table: "project_members",
                columns: new[] { "tenant_id", "user_id" },
                filter: "ended_on IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_project_members_tenant_user_ended",
                schema: "platform",
                table: "project_members",
                columns: new[] { "tenant_id", "user_id", "ended_on" });

            migrationBuilder.CreateIndex(
                name: "ix_project_members_project_id",
                schema: "platform",
                table: "project_members",
                columns: new[] { "tenant_id", "project_id" });

            migrationBuilder.CreateIndex(
                name: "ix_project_members_tenant_id_added_by",
                schema: "platform",
                table: "project_members",
                columns: new[] { "tenant_id", "added_by" });

            migrationBuilder.EnableTenantRowLevelSecurity("platform", "project_members");

            // Attach the real cross-schema composite FK to core.projects(tenant_id, id) (Spec 01 §4.3, 00 §5.4)
            // when core.projects is already migrated. When Platform migrates before Core, Core's
            // 20261203120000_AddProjectMembersCoreProjectFk migration attaches the same constraint.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF to_regclass('core.projects') IS NOT NULL
                       AND NOT EXISTS (
                           SELECT 1
                           FROM pg_constraint c
                           JOIN pg_class t ON t.oid = c.conrelid
                           JOIN pg_namespace n ON n.oid = t.relnamespace
                           WHERE n.nspname = 'platform'
                             AND t.relname = 'project_members'
                             AND c.conname = 'fk_project_members_projects_tenant_id_project_id'
                       ) THEN
                        ALTER TABLE platform.project_members
                            ADD CONSTRAINT fk_project_members_projects_tenant_id_project_id
                            FOREIGN KEY (tenant_id, project_id)
                            REFERENCES core.projects (tenant_id, id)
                            ON DELETE RESTRICT;
                    END IF;

                    IF EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'app') THEN
                        GRANT USAGE ON SCHEMA platform TO app;
                        GRANT SELECT, INSERT, UPDATE ON TABLE platform.project_members TO app;
                    END IF;
                END $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "project_members",
                schema: "platform");
        }
    }
}
