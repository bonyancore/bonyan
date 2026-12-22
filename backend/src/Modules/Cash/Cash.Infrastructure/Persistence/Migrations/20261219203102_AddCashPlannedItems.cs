using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCashPlannedItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "planned_items",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    direction = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    expected_date = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    confidence = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_planned_items", x => x.id);
                    table.CheckConstraint("ck_planned_items_amount", "amount > 0");
                    table.CheckConstraint("ck_planned_items_category", "category IN ('overhead','loan','tax','deposit','equity','other')");
                    table.CheckConstraint("ck_planned_items_confidence", "confidence IN ('committed','expected','assumed')");
                    table.CheckConstraint("ck_planned_items_direction", "direction IN ('inflow','outflow')");
                    table.CheckConstraint("ck_planned_items_status", "status IN ('planned','realized','cancelled')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_planned_items_date_status",
                schema: "cash",
                table: "planned_items",
                columns: new[] { "tenant_id", "expected_date", "status" });

            migrationBuilder.EnableTenantRowLevelSecurity("cash", "planned_items");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("cash", "planned_items");

            migrationBuilder.DropTable(
                name: "planned_items",
                schema: "cash");
        }
    }
}
