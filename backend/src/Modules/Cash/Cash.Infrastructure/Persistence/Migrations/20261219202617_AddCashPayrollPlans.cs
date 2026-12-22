using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCashPayrollPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "payroll_plans",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    pay_date = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    headcount = table.Column<int>(type: "integer", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payroll_plans", x => x.id);
                    table.CheckConstraint("ck_payroll_plans_amount", "amount > 0");
                    table.CheckConstraint("ck_payroll_plans_category", "category IN ('direct_labor','site_staff','head_office','subcontract_labor','other')");
                    table.CheckConstraint("ck_payroll_plans_headcount", "headcount IS NULL OR headcount >= 0");
                    table.CheckConstraint("ck_payroll_plans_status", "status IN ('planned','approved','paid','cancelled')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_payroll_plans_paydate_status",
                schema: "cash",
                table: "payroll_plans",
                columns: new[] { "tenant_id", "pay_date", "status" });

            migrationBuilder.EnableTenantRowLevelSecurity("cash", "payroll_plans");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("cash", "payroll_plans");

            migrationBuilder.DropTable(
                name: "payroll_plans",
                schema: "cash");
        }
    }
}
