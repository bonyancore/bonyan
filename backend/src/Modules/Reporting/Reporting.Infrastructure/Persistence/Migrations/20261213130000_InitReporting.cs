using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Reporting.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ReportingDbContext))]
[Migration("20261213130000_InitReporting")]
public sealed class InitReporting : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE reporting.rm_project (
                tenant_id uuid NOT NULL,
                project_id uuid NOT NULL,
                code text NULL,
                name_ar text NULL,
                status text NULL,
                currency text NULL,
                actual_pct numeric(9,6) NULL,
                as_of timestamp with time zone NOT NULL,
                backfilled_at timestamp with time zone NULL,
                CONSTRAINT pk_rm_project PRIMARY KEY (tenant_id, project_id)
            );
            CREATE TABLE reporting.rm_trade_scorecard (
                tenant_id uuid NOT NULL,
                project_id uuid NOT NULL,
                work_package_id uuid NOT NULL,
                code text NULL,
                name_ar text NULL,
                is_archived boolean NOT NULL DEFAULT false,
                actual_pct numeric(9,6) NULL,
                as_of timestamp with time zone NOT NULL,
                CONSTRAINT pk_rm_trade_scorecard PRIMARY KEY (tenant_id, project_id, work_package_id)
            );
            """);
        migrationBuilder.EnableTenantRowLevelSecurity(ReportingDbContext.Schema, "rm_project");
        migrationBuilder.EnableTenantRowLevelSecurity(ReportingDbContext.Schema, "rm_trade_scorecard");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableTenantRowLevelSecurity(ReportingDbContext.Schema, "rm_project");
        migrationBuilder.DisableTenantRowLevelSecurity(ReportingDbContext.Schema, "rm_trade_scorecard");
        migrationBuilder.Sql("DROP TABLE reporting.rm_trade_scorecard; DROP TABLE reporting.rm_project;");
    }
}
