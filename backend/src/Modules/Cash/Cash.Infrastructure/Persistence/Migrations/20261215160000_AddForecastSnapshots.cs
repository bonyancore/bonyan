using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cash.Infrastructure.Persistence.Migrations;

/// <summary>
/// CSH-202: per-project metadata for the latest successful forecast refresh.
/// Stores the monotonic input version, deterministic input fingerprint, consumed Dirty version
/// (separate from input version), refresh timestamp and calculation parameters.
/// </summary>
[DbContext(typeof(CashDbContext))]
[Migration("20261215160000_AddForecastSnapshots")]
public partial class AddForecastSnapshots : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE cash.forecast_snapshots (
                id                      UUID           NOT NULL DEFAULT gen_random_uuid(),
                tenant_id               UUID           NOT NULL,
                project_id              UUID           NOT NULL,
                input_version           BIGINT         NOT NULL CHECK (input_version >= 1),
                input_fingerprint       CHAR(64)       NOT NULL CHECK (input_fingerprint ~ '^[0-9a-f]{64}$'),
                consumed_dirty_version  BIGINT         NULL,
                last_refreshed_at       TIMESTAMPTZ    NOT NULL,
                start_week              DATE           NOT NULL,
                weeks                   INT            NOT NULL CHECK (weeks BETWEEN 1 AND 52),
                floor_amount            NUMERIC(18,4)  NOT NULL DEFAULT 0 CHECK (floor_amount >= 0),
                row_version             BIGINT         NOT NULL DEFAULT 0,
                CONSTRAINT pk_forecast_snapshots PRIMARY KEY (id),
                CONSTRAINT uq_forecast_snapshots_tenant_project UNIQUE (tenant_id, project_id)
            );

            ALTER TABLE cash.forecast_snapshots ENABLE ROW LEVEL SECURITY;
            ALTER TABLE cash.forecast_snapshots FORCE ROW LEVEL SECURITY;
            CREATE POLICY tenant_isolation ON cash.forecast_snapshots
                FOR ALL
                USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE IF EXISTS cash.forecast_snapshots;");
    }
}
