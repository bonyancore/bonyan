using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Reporting.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ReportingDbContext))]
[Migration("20261221000000_AddExceptionOwnerExplanationDueAt")]
public sealed class AddExceptionOwnerExplanationDueAt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE reporting.rm_exceptions
                ADD COLUMN IF NOT EXISTS owner_id uuid NULL,
                ADD COLUMN IF NOT EXISTS explanation text NULL,
                ADD COLUMN IF NOT EXISTS due_at timestamp with time zone NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE reporting.rm_exceptions
                DROP COLUMN IF EXISTS due_at,
                DROP COLUMN IF EXISTS explanation,
                DROP COLUMN IF EXISTS owner_id;
            """);
    }
}