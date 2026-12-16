using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Procurement.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ProcurementDbContext))]
[Migration("20261213140000_AddPaymentBankAccountSnapshots")]
public partial class AddPaymentBankAccountSnapshots : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "bank_account_id",
            schema: "procurement",
            table: "payments",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "bank_name_snapshot",
            schema: "procurement",
            table: "payments",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "account_name_snapshot",
            schema: "procurement",
            table: "payments",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "masked_iban_snapshot",
            schema: "procurement",
            table: "payments",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "bank_account_id", schema: "procurement", table: "payments");
        migrationBuilder.DropColumn(name: "bank_name_snapshot", schema: "procurement", table: "payments");
        migrationBuilder.DropColumn(name: "account_name_snapshot", schema: "procurement", table: "payments");
        migrationBuilder.DropColumn(name: "masked_iban_snapshot", schema: "procurement", table: "payments");
    }
}
