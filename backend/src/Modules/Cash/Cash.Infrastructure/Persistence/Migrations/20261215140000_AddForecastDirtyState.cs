using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cash.Infrastructure.Persistence.Migrations;

/// <summary>
/// CSH-201 → CSH-202: per-project forecast dirty marker written with receivable/payable changes.
/// </summary>
[DbContext(typeof(CashDbContext))]
[Migration("20261215140000_AddForecastDirtyState")]
public partial class AddForecastDirtyState : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE cash.forecast_dirty_state (
                id           UUID         NOT NULL DEFAULT gen_random_uuid(),
                tenant_id    UUID         NOT NULL,
                project_id   UUID         NOT NULL,
                dirty_since  TIMESTAMPTZ  NOT NULL,
                reason       TEXT         NOT NULL,
                version      BIGINT       NOT NULL DEFAULT 1,
                updated_at   TIMESTAMPTZ  NOT NULL DEFAULT now(),
                CONSTRAINT pk_forecast_dirty_state PRIMARY KEY (id),
                CONSTRAINT uq_forecast_dirty_state_tenant_project UNIQUE (tenant_id, project_id)
            );

            CREATE INDEX ix_forecast_dirty_state_due
                ON cash.forecast_dirty_state (dirty_since);

            ALTER TABLE cash.forecast_dirty_state ENABLE ROW LEVEL SECURITY;
            ALTER TABLE cash.forecast_dirty_state FORCE ROW LEVEL SECURITY;
            CREATE POLICY tenant_isolation ON cash.forecast_dirty_state
                FOR ALL
                USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE IF EXISTS cash.forecast_dirty_state;");
    }
}
