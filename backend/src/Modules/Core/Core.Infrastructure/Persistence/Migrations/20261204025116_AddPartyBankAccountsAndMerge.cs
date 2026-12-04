using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPartyBankAccountsAndMerge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "party_bank_accounts",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bank_name = table.Column<string>(type: "text", nullable: false),
                    branch_name = table.Column<string>(type: "text", nullable: true),
                    account_name = table.Column<string>(type: "text", nullable: false),
                    currency = table.Column<string>(type: "text", nullable: false),
                    encrypted_iban = table.Column<string>(type: "text", nullable: false),
                    masked_iban = table.Column<string>(type: "text", nullable: false),
                    iban_hash = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    evidence_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    verified_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    verified_by = table.Column<Guid>(type: "uuid", nullable: true),
                    rejection_reason = table.Column<string>(type: "text", nullable: true),
                    superseded_by_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_party_bank_accounts", x => x.id);
                    table.ForeignKey(
                        name: "fk_party_bank_accounts_parties_party_id",
                        column: x => x.party_id,
                        principalSchema: "core",
                        principalTable: "parties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "party_duplicate_candidates",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    primary_party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    score = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    reason_codes = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    reviewed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_party_duplicate_candidates", x => x.id);
                    table.CheckConstraint("ck_party_duplicate_candidates_pair", "primary_party_id <> candidate_party_id");
                    table.CheckConstraint("ck_party_duplicate_candidates_score", "score >= 0 AND score <= 100");
                    table.CheckConstraint("ck_party_duplicate_candidates_status", "status IN ('open','confirmed','dismissed')");
                });

            migrationBuilder.CreateTable(
                name: "party_merge_log",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_party_no = table.Column<string>(type: "text", nullable: false),
                    target_party_no = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    reassigned_project_count = table.Column<int>(type: "integer", nullable: false),
                    merged_by = table.Column<Guid>(type: "uuid", nullable: false),
                    merged_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_party_merge_log", x => x.id);
                    table.CheckConstraint("ck_party_merge_log_distinct", "source_party_id <> target_party_id");
                    table.CheckConstraint("ck_party_merge_log_reassigned", "reassigned_project_count >= 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_party_bank_accounts_party_id",
                schema: "core",
                table: "party_bank_accounts",
                column: "party_id");

            migrationBuilder.CreateIndex(
                name: "ix_party_bank_accounts_tenant_id_iban_hash",
                schema: "core",
                table: "party_bank_accounts",
                columns: new[] { "tenant_id", "iban_hash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_party_bank_accounts_tenant_id_party_id",
                schema: "core",
                table: "party_bank_accounts",
                columns: new[] { "tenant_id", "party_id" });

            migrationBuilder.CreateIndex(
                name: "ix_party_bank_accounts_tenant_id_status",
                schema: "core",
                table: "party_bank_accounts",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_party_duplicate_candidates_tenant_id_primary_party_id_candi",
                schema: "core",
                table: "party_duplicate_candidates",
                columns: new[] { "tenant_id", "primary_party_id", "candidate_party_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_party_duplicate_candidates_tenant_id_status",
                schema: "core",
                table: "party_duplicate_candidates",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_party_merge_log_tenant_id_source_party_id",
                schema: "core",
                table: "party_merge_log",
                columns: new[] { "tenant_id", "source_party_id" });

            migrationBuilder.CreateIndex(
                name: "ix_party_merge_log_tenant_id_target_party_id",
                schema: "core",
                table: "party_merge_log",
                columns: new[] { "tenant_id", "target_party_id" });

            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_bank_accounts");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_duplicate_candidates");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_merge_log");

            // The merge log is append-only: block UPDATE and DELETE at the database level, not just in code.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION core.reject_party_merge_log_mutation() RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'core.party_merge_log is append-only; % is not permitted.', TG_OP;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trg_party_merge_log_append_only
                BEFORE UPDATE OR DELETE ON core.party_merge_log
                FOR EACH ROW EXECUTE FUNCTION core.reject_party_merge_log_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_party_merge_log_append_only ON core.party_merge_log;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS core.reject_party_merge_log_mutation();");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "party_merge_log");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "party_duplicate_candidates");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "party_bank_accounts");

            migrationBuilder.DropTable(
                name: "party_bank_accounts",
                schema: "core");

            migrationBuilder.DropTable(
                name: "party_duplicate_candidates",
                schema: "core");

            migrationBuilder.DropTable(
                name: "party_merge_log",
                schema: "core");
        }
    }
}
