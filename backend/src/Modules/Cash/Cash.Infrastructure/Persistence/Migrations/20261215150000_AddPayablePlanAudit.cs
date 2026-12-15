using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cash.Infrastructure.Persistence.Migrations;

/// <summary>
/// CSH-201: audit trail for payable payment-date proposals, confirmations, rejections and plans.
/// </summary>
[DbContext(typeof(CashDbContext))]
[Migration("20261215150000_AddPayablePlanAudit")]
public partial class AddPayablePlanAudit : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE cash.payable_plan_audit (
                id                UUID         NOT NULL DEFAULT gen_random_uuid(),
                tenant_id         UUID         NOT NULL,
                project_id        UUID         NOT NULL,
                payable_id        UUID         NOT NULL,
                action            TEXT         NOT NULL,
                priority          INT,
                proposed_pay_date DATE,
                planned_pay_date  DATE,
                reason            TEXT,
                actor_id          UUID         NOT NULL,
                occurred_at       TIMESTAMPTZ  NOT NULL,
                CONSTRAINT pk_payable_plan_audit PRIMARY KEY (id)
            );

            CREATE INDEX ix_payable_plan_audit_tenant_payable_time
                ON cash.payable_plan_audit (tenant_id, payable_id, occurred_at);

            ALTER TABLE cash.payable_plan_audit ENABLE ROW LEVEL SECURITY;
            ALTER TABLE cash.payable_plan_audit FORCE ROW LEVEL SECURITY;
            CREATE POLICY tenant_isolation ON cash.payable_plan_audit
                FOR ALL
                USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE IF EXISTS cash.payable_plan_audit;");
    }
}
