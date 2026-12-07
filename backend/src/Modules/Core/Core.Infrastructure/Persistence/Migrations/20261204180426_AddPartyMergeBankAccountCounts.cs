using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPartyMergeBankAccountCounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "dismissed_duplicate_candidate_count",
                schema: "core",
                table: "party_merge_log",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "reassigned_bank_account_count",
                schema: "core",
                table: "party_merge_log",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_merge_log_dismissed",
                schema: "core",
                table: "party_merge_log",
                sql: "dismissed_duplicate_candidate_count >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_merge_log_reassigned_accounts",
                schema: "core",
                table: "party_merge_log",
                sql: "reassigned_bank_account_count >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_party_merge_log_dismissed",
                schema: "core",
                table: "party_merge_log");

            migrationBuilder.DropCheckConstraint(
                name: "ck_party_merge_log_reassigned_accounts",
                schema: "core",
                table: "party_merge_log");

            migrationBuilder.DropColumn(
                name: "dismissed_duplicate_candidate_count",
                schema: "core",
                table: "party_merge_log");

            migrationBuilder.DropColumn(
                name: "reassigned_bank_account_count",
                schema: "core",
                table: "party_merge_log");
        }
    }
}
