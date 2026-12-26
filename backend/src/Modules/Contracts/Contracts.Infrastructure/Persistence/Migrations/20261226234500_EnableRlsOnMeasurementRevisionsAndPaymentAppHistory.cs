using Construction.Contracts.Infrastructure.Persistence;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Contracts.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(ContractsDbContext))]
    [Migration("20261226234500_EnableRlsOnMeasurementRevisionsAndPaymentAppHistory")]
    public partial class EnableRlsOnMeasurementRevisionsAndPaymentAppHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "measurement_sheet_revisions");
            migrationBuilder.EnableTenantRowLevelSecurity("contracts", "payment_application_history");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "payment_application_history");
            migrationBuilder.DisableTenantRowLevelSecurity("contracts", "measurement_sheet_revisions");
        }
    }
}