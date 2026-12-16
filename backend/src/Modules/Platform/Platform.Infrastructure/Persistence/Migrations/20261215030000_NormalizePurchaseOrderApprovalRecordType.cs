using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations;

/// <summary>
/// Approval policies used to be saved with the short record type <c>purchase_order</c>,
/// while Procurement requests approval with the module-qualified
/// <c>procurement.purchase_order</c>. The matcher compares the value exactly, so those
/// policies never matched and Submit answered <c>platform.approval_no_policy</c>.
/// This migration rewrites the stored value so existing policies keep working.
/// </summary>
[DbContext(typeof(PlatformDbContext))]
[Migration("20261215030000_NormalizePurchaseOrderApprovalRecordType")]
public partial class NormalizePurchaseOrderApprovalRecordType : Migration
{
    private const string OldRecordType = "purchase_order";
    private const string NewRecordType = "procurement.purchase_order";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"""
            UPDATE platform.approval_policies
            SET record_type = '{NewRecordType}'
            WHERE record_type = '{OldRecordType}';
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"""
            UPDATE platform.approval_policies
            SET record_type = '{OldRecordType}'
            WHERE record_type = '{NewRecordType}';
            """);
    }
}
