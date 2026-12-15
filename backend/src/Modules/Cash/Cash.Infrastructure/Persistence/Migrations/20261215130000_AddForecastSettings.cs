using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cash.Infrastructure.Persistence.Migrations;

/// <summary>
/// CSH-202 (Spec 10 BR-CSH-06): per-project forecast settings holding the opening balance.
/// </summary>
[DbContext(typeof(CashDbContext))]
[Migration("20261215130000_AddForecastSettings")]
public partial class AddForecastSettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE cash.forecast_settings (
                id                      UUID           NOT NULL DEFAULT gen_random_uuid(),
                tenant_id               UUID           NOT NULL,
                project_id              UUID           NOT NULL,
                opening_balance_amount  NUMERIC(18,4)  NOT NULL DEFAULT 0 CHECK (opening_balance_amount >= 0),
                currency                CHAR(3)        NOT NULL DEFAULT 'SAR' CHECK (currency ~ '^[A-Z]{3}$'),
                opening_balance_date    DATE           NOT NULL DEFAULT CURRENT_DATE,
                created_at              TIMESTAMPTZ    NOT NULL DEFAULT now(),
                created_by              UUID           NOT NULL,
                updated_at              TIMESTAMPTZ    NOT NULL DEFAULT now(),
                updated_by              UUID           NOT NULL,
                row_version             BIGINT         NOT NULL DEFAULT 0,
                CONSTRAINT pk_forecast_settings PRIMARY KEY (id),
                CONSTRAINT uq_forecast_settings_tenant_project UNIQUE (tenant_id, project_id)
            );

            ALTER TABLE cash.forecast_settings ENABLE ROW LEVEL SECURITY;
            ALTER TABLE cash.forecast_settings FORCE ROW LEVEL SECURITY;
            CREATE POLICY tenant_isolation ON cash.forecast_settings
                FOR ALL
                USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE IF EXISTS cash.forecast_settings;");
    }
}
