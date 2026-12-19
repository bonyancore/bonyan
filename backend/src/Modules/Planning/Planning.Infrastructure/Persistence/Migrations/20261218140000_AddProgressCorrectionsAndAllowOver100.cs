using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Planning.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlanningDbContext))]
[Migration("20261218140000_AddProgressCorrectionsAndAllowOver100")]
public sealed class AddProgressCorrectionsAndAllowOver100 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE planning.progress_entries ADD COLUMN supersedes_progress_record_id UUID NULL;
            ALTER TABLE planning.progress_entries DROP CONSTRAINT IF EXISTS ck_progress_entry_status;
            ALTER TABLE planning.progress_entries
                ADD CONSTRAINT ck_progress_entry_status
                CHECK (status IN ('entered','verified','rejected','superseded'));
            ALTER TABLE planning.planning_settings
                ADD COLUMN progress_allow_over_100 BOOLEAN NOT NULL DEFAULT FALSE;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE planning.planning_settings DROP COLUMN IF EXISTS progress_allow_over_100;
            ALTER TABLE planning.progress_entries DROP CONSTRAINT IF EXISTS ck_progress_entry_status;
            ALTER TABLE planning.progress_entries
                ADD CONSTRAINT ck_progress_entry_status
                CHECK (status IN ('entered','verified','rejected'));
            ALTER TABLE planning.progress_entries DROP COLUMN IF EXISTS supersedes_progress_record_id;
            """);
    }
}
