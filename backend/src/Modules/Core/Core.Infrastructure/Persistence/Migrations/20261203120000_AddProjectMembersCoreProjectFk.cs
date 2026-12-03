using Construction.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// PLT-108 / Spec 01 §4.3 / 00 §5.4: Ensures the cross-schema composite foreign key from
    /// <c>platform.project_members(tenant_id, project_id)</c> to <c>core.projects(tenant_id, id)</c>
    /// is attached regardless of whether Platform or Core migrations ran first.
    /// </summary>
    [DbContext(typeof(CoreDbContext))]
    [Migration("20261203120000_AddProjectMembersCoreProjectFk")]
    public partial class AddProjectMembersCoreProjectFk : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF to_regclass('platform.project_members') IS NOT NULL
                       AND to_regclass('core.projects') IS NOT NULL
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
                END $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF to_regclass('platform.project_members') IS NOT NULL THEN
                        ALTER TABLE platform.project_members
                            DROP CONSTRAINT IF EXISTS fk_project_members_projects_tenant_id_project_id;
                    END IF;
                END $$;
                """);
        }
    }
}
