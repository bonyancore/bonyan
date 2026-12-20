using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Planning.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlanningDbContext))]
[Migration("20261218130000_AddDailyReportStructuredDetails")]
public sealed class AddDailyReportStructuredDetails : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE planning.daily_reports
                ADD COLUMN equipment_json jsonb NOT NULL DEFAULT '[]'::jsonb,
                ADD COLUMN deliveries_json jsonb NOT NULL DEFAULT '[]'::jsonb,
                ADD COLUMN visitors_json jsonb NOT NULL DEFAULT '[]'::jsonb,
                ADD COLUMN blockers_json jsonb NOT NULL DEFAULT '[]'::jsonb,
                ADD COLUMN quantity_lines_json jsonb NOT NULL DEFAULT '[]'::jsonb;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE planning.daily_reports
                DROP COLUMN IF EXISTS equipment_json,
                DROP COLUMN IF EXISTS deliveries_json,
                DROP COLUMN IF EXISTS visitors_json,
                DROP COLUMN IF EXISTS blockers_json,
                DROP COLUMN IF EXISTS quantity_lines_json;
            """);
    }
}
