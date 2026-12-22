using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Cash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReceivableReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "source_parent_id",
                schema: "cash",
                table: "receivables",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "receivable_receipts",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receivable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    received_date = table.Column<DateOnly>(type: "date", nullable: false),
                    amount_base = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_receivable_receipts", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_receivable_receipts_tenant_receivable_time",
                schema: "cash",
                table: "receivable_receipts",
                columns: new[] { "tenant_id", "receivable_id", "occurred_at" });

            migrationBuilder.EnableTenantRowLevelSecurity("cash", "receivable_receipts");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("cash", "receivable_receipts");

            migrationBuilder.DropTable(
                name: "receivable_receipts",
                schema: "cash");

            migrationBuilder.DropColumn(
                name: "source_parent_id",
                schema: "cash",
                table: "receivables");
        }
    }
}
