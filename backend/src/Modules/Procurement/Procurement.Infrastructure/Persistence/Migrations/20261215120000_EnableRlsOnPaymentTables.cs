using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations;

/// <summary>
/// Enables and forces PostgreSQL tenant RLS on <c>procurement.payment_batches</c>,
/// <c>procurement.payments</c>, and <c>procurement.payment_allocations</c>.
/// </summary>
[DbContext(typeof(ProcurementDbContext))]
[Migration("20261215120000_EnableRlsOnPaymentTables")]
public partial class EnableRlsOnPaymentTables : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnableTenantRowLevelSecurity("procurement", "payment_batches");
        migrationBuilder.EnableTenantRowLevelSecurity("procurement", "payments");
        migrationBuilder.EnableTenantRowLevelSecurity("procurement", "payment_allocations");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableTenantRowLevelSecurity("procurement", "payment_allocations");
        migrationBuilder.DisableTenantRowLevelSecurity("procurement", "payments");
        migrationBuilder.DisableTenantRowLevelSecurity("procurement", "payment_batches");
    }
}
