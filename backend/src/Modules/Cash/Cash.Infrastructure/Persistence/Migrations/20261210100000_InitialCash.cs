using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cash.Infrastructure.Persistence.Migrations;

/// <summary>
/// CSH-201 initial schema: cash.receivables and cash.payables.
/// Spec 10 §2: receivables (inflows) + payables (outflows) with RLS, audit columns,
/// confidence enum, priority, and unique source constraint.
/// Spec 00 §3.2: created_by, updated_by, row_version on every tenant table.
/// </summary>
[Microsoft.EntityFrameworkCore.Infrastructure.DbContext(typeof(CashDbContext))]
public partial class InitialCash : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE SCHEMA IF NOT EXISTS cash;
            GRANT USAGE ON SCHEMA cash TO app;
            ALTER DEFAULT PRIVILEGES IN SCHEMA cash
                GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app;
            ALTER DEFAULT PRIVILEGES IN SCHEMA cash
                GRANT USAGE, SELECT ON SEQUENCES TO app;

            -- ── Receivables (expected inflows) ──────────────────────────────────
            CREATE TABLE cash.receivables (
                id              UUID                     NOT NULL DEFAULT gen_random_uuid(),
                tenant_id       UUID                     NOT NULL,
                project_id      UUID                     NOT NULL,
                source_type     TEXT                     NOT NULL,
                source_id       UUID                     NOT NULL,
                source_version  INT                      NOT NULL DEFAULT 1,
                expected_date   DATE                     NOT NULL,
                amount_base     NUMERIC(18,4)            NOT NULL CHECK (amount_base > 0),
                currency        TEXT                     NOT NULL,
                probability_pct INT                      NOT NULL CHECK (probability_pct BETWEEN 0 AND 100),
                confidence      TEXT                     NOT NULL CHECK (confidence IN ('high','medium','low')),
                received        BOOLEAN                  NOT NULL DEFAULT FALSE,
                received_date   DATE,
                received_amount_base NUMERIC(18,4)       CHECK (received_amount_base > 0),
                notes           TEXT,
                created_at      TIMESTAMPTZ              NOT NULL DEFAULT now(),
                created_by      UUID                     NOT NULL,
                updated_at      TIMESTAMPTZ              NOT NULL DEFAULT now(),
                updated_by      UUID                     NOT NULL,
                row_version     BIGINT                   NOT NULL DEFAULT 0,
                CONSTRAINT pk_receivables PRIMARY KEY (id),
                CONSTRAINT uq_receivables_tenant_source UNIQUE (tenant_id, source_id, source_type)
            );

            CREATE INDEX ix_receivables_tenant_project_date
                ON cash.receivables (tenant_id, project_id, expected_date);
            CREATE INDEX ix_receivables_tenant_received
                ON cash.receivables (tenant_id, received, expected_date)
                WHERE received = FALSE;

            ALTER TABLE cash.receivables ENABLE ROW LEVEL SECURITY;
            ALTER TABLE cash.receivables FORCE ROW LEVEL SECURITY;
            CREATE POLICY tenant_isolation ON cash.receivables
                FOR ALL
                USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);

            -- ── Payables (expected outflows) ─────────────────────────────────────
            CREATE TABLE cash.payables (
                id              UUID                     NOT NULL DEFAULT gen_random_uuid(),
                tenant_id       UUID                     NOT NULL,
                project_id      UUID                     NOT NULL,
                source_type     TEXT                     NOT NULL,
                source_id       UUID                     NOT NULL,
                source_version  INT                      NOT NULL DEFAULT 1,
                due_date        DATE                     NOT NULL,
                amount_base     NUMERIC(18,4)            NOT NULL CHECK (amount_base > 0),
                currency        TEXT                     NOT NULL,
                priority        INT                      NOT NULL CHECK (priority BETWEEN 1 AND 5),
                payment_terms   TEXT,
                paid            BOOLEAN                  NOT NULL DEFAULT FALSE,
                paid_date       DATE,
                paid_amount_base NUMERIC(18,4)           CHECK (paid_amount_base > 0),
                notes           TEXT,
                created_at      TIMESTAMPTZ              NOT NULL DEFAULT now(),
                created_by      UUID                     NOT NULL,
                updated_at      TIMESTAMPTZ              NOT NULL DEFAULT now(),
                updated_by      UUID                     NOT NULL,
                row_version     BIGINT                   NOT NULL DEFAULT 0,
                CONSTRAINT pk_payables PRIMARY KEY (id),
                CONSTRAINT uq_payables_tenant_source UNIQUE (tenant_id, source_id, source_type)
            );

            CREATE INDEX ix_payables_tenant_project_due
                ON cash.payables (tenant_id, project_id, due_date);
            CREATE INDEX ix_payables_tenant_unpaid
                ON cash.payables (tenant_id, paid, due_date)
                WHERE paid = FALSE;

            ALTER TABLE cash.payables ENABLE ROW LEVEL SECURITY;
            ALTER TABLE cash.payables FORCE ROW LEVEL SECURITY;
            CREATE POLICY tenant_isolation ON cash.payables
                FOR ALL
                USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE IF EXISTS cash.payables;
            DROP TABLE IF EXISTS cash.receivables;
            DROP SCHEMA IF EXISTS cash CASCADE;
            """);
    }
}
