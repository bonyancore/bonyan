using Construction.Cash.Infrastructure.Persistence;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cash.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(CashDbContext))]
    [Migration("20261222090000_EnableRlsOnPaymentProposals")]
    public partial class EnableRlsOnPaymentProposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnableTenantRowLevelSecurity("cash", "payment_proposals");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("cash", "payment_proposals");
        }
    }
}
