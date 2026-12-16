using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cash.Infrastructure.Persistence.Migrations;

/// <summary>
/// CSH-201: adds dispute lifecycle, planned/proposed pay dates and Spec 1–4 priority
/// to cash.payables (Spec 10 §6.3 BR-CSH-18/19/21).
/// </summary>
[DbContext(typeof(CashDbContext))]
[Migration("20261215120000_AddPayableLifecycle")]
public partial class AddPayableLifecycle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE cash.payables SET priority = 4 WHERE priority > 4;

            ALTER TABLE cash.payables
                ADD COLUMN status TEXT NOT NULL DEFAULT 'matched',
                ADD COLUMN previous_status TEXT,
                ADD COLUMN disputed_reason TEXT,
                ADD COLUMN planned_pay_date DATE,
                ADD COLUMN proposed_pay_date DATE,
                ADD COLUMN proposed_pay_reason TEXT,
                ADD COLUMN planned_pay_reason TEXT;

            ALTER TABLE cash.payables
                DROP CONSTRAINT IF EXISTS ck_payables_status_spec,
                ADD CONSTRAINT ck_payables_status_spec CHECK (status IN
                    ('registered','matched','approved','scheduled','partly_paid','paid','disputed','cancelled'));

            ALTER TABLE cash.payables
                DROP CONSTRAINT IF EXISTS payables_priority_check,
                DROP CONSTRAINT IF EXISTS ck_payables_priority_spec,
                ADD CONSTRAINT ck_payables_priority_spec CHECK (priority BETWEEN 1 AND 4);

            CREATE INDEX ix_payables_tenant_project_status
                ON cash.payables (tenant_id, project_id, status);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP INDEX IF EXISTS cash.ix_payables_tenant_project_status;
            ALTER TABLE cash.payables
                DROP CONSTRAINT IF EXISTS ck_payables_priority_spec;
            ALTER TABLE cash.payables
                DROP CONSTRAINT IF EXISTS ck_payables_status_spec;
            ALTER TABLE cash.payables
                DROP COLUMN IF EXISTS planned_pay_reason,
                DROP COLUMN IF EXISTS proposed_pay_date,
                DROP COLUMN IF EXISTS proposed_pay_reason,
                DROP COLUMN IF EXISTS planned_pay_date,
                DROP COLUMN IF EXISTS disputed_reason,
                DROP COLUMN IF EXISTS previous_status,
                DROP COLUMN IF EXISTS status;
            """);
    }
}
