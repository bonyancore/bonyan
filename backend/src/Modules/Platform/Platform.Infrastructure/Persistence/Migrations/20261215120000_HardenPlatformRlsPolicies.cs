using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations;

/// <summary>
/// Enables and forces PostgreSQL tenant RLS on <c>platform.plan_downgrade_reviews</c> and
/// hardens the <c>tenant_isolation</c> policies on <c>platform.outbox</c>,
/// <c>platform.job_runs</c>, <c>platform.import_batches</c>, <c>platform.import_rows</c>,
/// and <c>platform.import_row_errors</c> with <c>NULLIF(..., '')</c> so empty
/// <c>app.tenant_id</c> fails closed with zero rows instead of throwing SQLSTATE 22P02.
/// </summary>
[DbContext(typeof(PlatformDbContext))]
[Migration("20261215120000_HardenPlatformRlsPolicies")]
public partial class HardenPlatformRlsPolicies : Migration
{
    private static readonly string[] NullIfTables =
    [
        "outbox",
        "job_runs",
        "import_batches",
        "import_rows",
        "import_row_errors"
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnableTenantRowLevelSecurity("platform", "plan_downgrade_reviews");

        foreach (var table in NullIfTables)
        {
            migrationBuilder.Sql($"""
                DROP POLICY IF EXISTS tenant_isolation ON platform.{table};
                CREATE POLICY tenant_isolation ON platform.{table}
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var table in NullIfTables)
        {
            migrationBuilder.Sql($"""
                DROP POLICY IF EXISTS tenant_isolation ON platform.{table};
                CREATE POLICY tenant_isolation ON platform.{table}
                    USING (tenant_id = current_setting('app.tenant_id', true)::uuid)
                    WITH CHECK (tenant_id = current_setting('app.tenant_id', true)::uuid);
                """);
        }

        migrationBuilder.DisableTenantRowLevelSecurity("platform", "plan_downgrade_reviews");
    }
}
