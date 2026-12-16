using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations;

/// <summary>
/// Enables and forces PostgreSQL tenant RLS on <c>core.trade_default_activities</c>.
/// </summary>
[DbContext(typeof(CoreDbContext))]
[Migration("20261215120000_EnableRlsOnTradeDefaultActivities")]
public partial class EnableRlsOnTradeDefaultActivities : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnableTenantRowLevelSecurity("core", "trade_default_activities");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableTenantRowLevelSecurity("core", "trade_default_activities");
    }
}
