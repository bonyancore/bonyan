using Construction.Persistence.Migrations;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ProcurementDbContext))]
[Migration("20261208120000_AddSupplierProfiles")]
public partial class AddSupplierProfiles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "supplier_profiles",
            schema: "procurement",
            columns: table => new
            {
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                party_id = table.Column<Guid>(type: "uuid", nullable: false),
                party_no = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                name_ar = table.Column<string>(type: "text", nullable: true),
                name_en = table.Column<string>(type: "text", nullable: true),
                party_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                core_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                status_before_core_block = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                status_reason = table.Column<string>(type: "text", nullable: true),
                payment_terms_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                credit_days = table.Column<int>(type: "integer", nullable: true),
                credit_limit_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                delivers_to_sites = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                lead_time_days_typical = table.Column<int>(type: "integer", nullable: true),
                tax_registration_checked_on = table.Column<DateOnly>(type: "date", nullable: true),
                blocked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                blocked_by = table.Column<Guid>(type: "uuid", nullable: true),
                notes = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_supplier_profiles", x => new { x.tenant_id, x.party_id });
                table.CheckConstraint(
                    "ck_supplier_profiles_profile_values",
                    "(credit_days IS NULL OR credit_days >= 0) AND " +
                    "(credit_limit_amount IS NULL OR credit_limit_amount >= 0) AND " +
                    "(lead_time_days_typical IS NULL OR lead_time_days_typical >= 0)");
                table.CheckConstraint(
                    "ck_supplier_profiles_status",
                    "status IN ('candidate', 'approved', 'on_hold', 'blocked')");
                table.CheckConstraint(
                    "ck_supplier_profiles_status_before_core_block",
                    "status_before_core_block IS NULL OR status_before_core_block IN ('candidate', 'approved')");
            });

        migrationBuilder.CreateIndex(
            name: "ix_supplier_profiles_tenant_name_ar",
            schema: "procurement",
            table: "supplier_profiles",
            columns: new[] { "tenant_id", "name_ar" });

        migrationBuilder.CreateIndex(
            name: "ix_supplier_profiles_tenant_status_party_no",
            schema: "procurement",
            table: "supplier_profiles",
            columns: new[] { "tenant_id", "status", "party_no" });

        migrationBuilder.EnableTenantRowLevelSecurity("procurement", "supplier_profiles");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisableTenantRowLevelSecurity("procurement", "supplier_profiles");
        migrationBuilder.DropTable(name: "supplier_profiles", schema: "procurement");
    }
}
