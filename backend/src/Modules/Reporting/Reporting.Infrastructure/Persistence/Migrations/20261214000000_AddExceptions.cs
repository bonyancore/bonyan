using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Construction.Reporting.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ReportingDbContext))]
[Migration("20261214000000_AddExceptions")]
public sealed class AddExceptions : Migration
{
    private static readonly string[] Tables = ["exception_rules", "exception_rule_overrides", "rm_exceptions"];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE reporting.exception_rules (
                tenant_id uuid NOT NULL,
                rule_code text NOT NULL,
                is_enabled boolean NOT NULL,
                severity text NOT NULL,
                threshold_1 numeric(18,4) NOT NULL,
                threshold_2 numeric(18,4) NULL,
                updated_by uuid NULL,
                updated_at timestamp with time zone NOT NULL,
                CONSTRAINT pk_exception_rules PRIMARY KEY (tenant_id, rule_code),
                CONSTRAINT ck_exception_rules_severity CHECK (severity IN ('warning', 'critical', 'info'))
            );

            CREATE TABLE reporting.exception_rule_overrides (
                tenant_id uuid NOT NULL,
                project_id uuid NOT NULL,
                rule_code text NOT NULL,
                is_enabled boolean NULL,
                threshold_1 numeric(18,4) NULL,
                threshold_2 numeric(18,4) NULL,
                reason text NULL,
                CONSTRAINT pk_exception_rule_overrides PRIMARY KEY (tenant_id, project_id, rule_code),
                CONSTRAINT ck_exception_rule_overrides_reason
                    CHECK (is_enabled IS DISTINCT FROM false OR (reason IS NOT NULL AND length(btrim(reason)) > 0))
            );

            CREATE TABLE reporting.rm_exceptions (
                id uuid NOT NULL CONSTRAINT pk_rm_exceptions PRIMARY KEY,
                tenant_id uuid NOT NULL,
                exception_key text NOT NULL,
                rule_code text NOT NULL,
                category text NOT NULL,
                severity text NOT NULL,
                state text NOT NULL,
                project_id uuid NOT NULL,
                work_package_id uuid NULL,
                ref_type text NOT NULL,
                ref_id uuid NOT NULL,
                measure_amount numeric(18,4) NULL,
                first_seen_at timestamp with time zone NOT NULL,
                last_seen_at timestamp with time zone NOT NULL,
                resolved_at timestamp with time zone NULL,
                resolved_reason text NULL,
                acknowledged_by uuid NULL,
                acknowledged_at timestamp with time zone NULL,
                snoozed_until date NULL,
                dismissed_by uuid NULL,
                dismissed_reason text NULL,
                row_version integer NOT NULL DEFAULT 1,
                CONSTRAINT ck_rm_exceptions_severity CHECK (severity IN ('warning', 'critical', 'info')),
                CONSTRAINT ck_rm_exceptions_state CHECK (state IN ('open', 'acknowledged', 'snoozed', 'dismissed', 'resolved'))
            );

            CREATE UNIQUE INDEX ux_rm_exceptions_active_key
                ON reporting.rm_exceptions (tenant_id, exception_key)
                WHERE state <> 'resolved';

            CREATE INDEX ix_rm_exceptions_project_state
                ON reporting.rm_exceptions (tenant_id, project_id, state);
            """);

        foreach (var table in Tables)
        {
            migrationBuilder.EnableTenantRowLevelSecurity(ReportingDbContext.Schema, table);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var table in Tables)
        {
            migrationBuilder.DisableTenantRowLevelSecurity(ReportingDbContext.Schema, table);
        }

        migrationBuilder.Sql("""
            DROP TABLE reporting.rm_exceptions;
            DROP TABLE reporting.exception_rule_overrides;
            DROP TABLE reporting.exception_rules;
            """);
    }
}
