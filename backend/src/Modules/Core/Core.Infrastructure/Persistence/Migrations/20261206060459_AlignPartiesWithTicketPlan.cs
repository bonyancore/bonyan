using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AlignPartiesWithTicketPlan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 107-B / 107-C tables are replaced by the plan's shape. party_merge_log rows are carried over to
            // core.merge_log below (the merge trail is append-only history and must survive); the old
            // party_bank_accounts / party_duplicate_candidates rows cannot be converted (old IBAN was stored
            // encrypted+hashed only, the plan stores iban/account_no per column) and are dropped.
            migrationBuilder.DropTable(
                name: "party_bank_accounts",
                schema: "core");

            migrationBuilder.DropTable(
                name: "party_duplicate_candidates",
                schema: "core");

            migrationBuilder.DropForeignKey(
                name: "fk_party_contacts_parties_party_id",
                schema: "core",
                table: "party_contacts");

            migrationBuilder.DropForeignKey(
                name: "fk_party_identifiers_parties_party_id",
                schema: "core",
                table: "party_identifiers");

            migrationBuilder.DropForeignKey(
                name: "fk_party_roles_parties_party_id",
                schema: "core",
                table: "party_roles");

            migrationBuilder.DropIndex(
                name: "ix_party_contacts_tenant_id_email",
                schema: "core",
                table: "party_contacts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_parties_block_state",
                schema: "core",
                table: "parties");

            migrationBuilder.DropCheckConstraint(
                name: "ck_parties_credit_limit",
                schema: "core",
                table: "parties");

            migrationBuilder.DropCheckConstraint(
                name: "ck_parties_merged_target",
                schema: "core",
                table: "parties");

            migrationBuilder.DropCheckConstraint(
                name: "ck_parties_name",
                schema: "core",
                table: "parties");

            migrationBuilder.DropCheckConstraint(
                name: "ck_parties_rating",
                schema: "core",
                table: "parties");

            migrationBuilder.RenameIndex(
                name: "ix_party_roles_tenant_id_party_id_role",
                schema: "core",
                table: "party_roles",
                newName: "ux_party_roles_party_role");

            migrationBuilder.RenameIndex(
                name: "ix_party_identifiers_tenant_id_id_type_normalized_value",
                schema: "core",
                table: "party_identifiers",
                newName: "ux_party_identifiers_type_normalized");

            migrationBuilder.RenameIndex(
                name: "ix_parties_tenant_id_party_no",
                schema: "core",
                table: "parties",
                newName: "ux_parties_tenant_party_no");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "qualified_until",
                schema: "core",
                table: "party_roles",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "timestamp with time zone",
                oldNullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "created_at",
                schema: "core",
                table: "party_roles",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "core",
                table: "party_roles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                schema: "core",
                table: "party_roles",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "updated_by",
                schema: "core",
                table: "party_roles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<DateOnly>(
                name: "valid_to",
                schema: "core",
                table: "party_identifiers",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "timestamp with time zone",
                oldNullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "created_at",
                schema: "core",
                table: "party_identifiers",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "core",
                table: "party_identifiers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                schema: "core",
                table: "party_identifiers",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "updated_by",
                schema: "core",
                table: "party_identifiers",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "merge_log",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_type = table.Column<string>(type: "text", nullable: false),
                    from_id = table.Column<Guid>(type: "uuid", nullable: false),
                    to_id = table.Column<Guid>(type: "uuid", nullable: false),
                    merged_by = table.Column<Guid>(type: "uuid", nullable: false),
                    merged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    repointed_counts = table.Column<string>(type: "jsonb", nullable: false),
                    undo_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_merge_log", x => x.id);
                    table.CheckConstraint("ck_merge_log_distinct", "from_id <> to_id");
                    table.CheckConstraint("ck_merge_log_entity_type", "entity_type IN ('party','material')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_party_roles_role_qualification_status",
                schema: "core",
                table: "party_roles",
                columns: new[] { "role", "qualification_status" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_roles_qualification",
                schema: "core",
                table: "party_roles",
                sql: "qualification_status IN ('not_required','pending','approved','conditional','expired')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_roles_role",
                schema: "core",
                table: "party_roles",
                sql: "role IN ('supplier','subcontractor','client','bank','consultant')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_identifiers_type",
                schema: "core",
                table: "party_identifiers",
                sql: "id_type IN ('tax_registration','commercial_register','tax_card','vat_registration','social_insurance','contractor_union','other')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_contacts_language",
                schema: "core",
                table: "party_contacts",
                sql: "language IN ('ar','en')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_contacts_type",
                schema: "core",
                table: "party_contacts",
                sql: "contact_type IN ('commercial','technical','accounts','legal','site','management')");

            migrationBuilder.CreateIndex(
                name: "ix_parties_merged_into_id",
                schema: "core",
                table: "parties",
                column: "merged_into_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_parties_block_scope_state",
                schema: "core",
                table: "parties",
                sql: "(status = 'blocked') = (block_scope IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_parties_merged_target",
                schema: "core",
                table: "parties",
                sql: "NOT (status = 'merged' AND merged_into_id IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_parties_name",
                schema: "core",
                table: "parties",
                sql: "(name_ar IS NOT NULL OR name_en IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_merge_log_tenant_id_from_id",
                schema: "core",
                table: "merge_log",
                columns: new[] { "tenant_id", "from_id" });

            migrationBuilder.CreateIndex(
                name: "ix_merge_log_tenant_id_to_id",
                schema: "core",
                table: "merge_log",
                columns: new[] { "tenant_id", "to_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_parties_parties_merged_into_id",
                schema: "core",
                table: "parties",
                column: "merged_into_id",
                principalSchema: "core",
                principalTable: "parties",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_party_contacts_parties_tenant_id_party_id",
                schema: "core",
                table: "party_contacts",
                columns: new[] { "tenant_id", "party_id" },
                principalSchema: "core",
                principalTable: "parties",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_party_identifiers_parties_tenant_id_party_id",
                schema: "core",
                table: "party_identifiers",
                columns: new[] { "tenant_id", "party_id" },
                principalSchema: "core",
                principalTable: "parties",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_party_roles_parties_tenant_id_party_id",
                schema: "core",
                table: "party_roles",
                columns: new[] { "tenant_id", "party_id" },
                principalSchema: "core",
                principalTable: "parties",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                INSERT INTO core.merge_log (id, tenant_id, entity_type, from_id, to_id, merged_by, merged_at, reason, repointed_counts, undo_until)
                SELECT id, tenant_id, 'party', source_party_id, target_party_id, merged_by, merged_at, reason,
                       jsonb_build_object('core.projects.client_party_id', reassigned_project_count,
                                          'core.party_bank_accounts', reassigned_bank_account_count),
                       merged_at
                FROM core.party_merge_log;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_party_merge_log_append_only ON core.party_merge_log;");
            migrationBuilder.DropTable(
                name: "party_merge_log",
                schema: "core");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS core.reject_party_merge_log_mutation();");

            // ---- 107-B: core.party_bank_accounts ----
            migrationBuilder.CreateTable(
                name: "party_bank_accounts",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bank_party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bank_name = table.Column<string>(type: "text", nullable: false),
                    branch = table.Column<string>(type: "text", nullable: true),
                    account_name = table.Column<string>(type: "text", nullable: false),
                    account_no = table.Column<string>(type: "text", nullable: true),
                    account_no_hash = table.Column<string>(type: "text", nullable: true),
                    iban = table.Column<string>(type: "text", nullable: true),
                    swift = table.Column<string>(type: "text", nullable: true),
                    currency = table.Column<string>(type: "text", nullable: false),
                    is_primary = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    verification_method = table.Column<string>(type: "text", nullable: true),
                    evidence_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    verified_by = table.Column<Guid>(type: "uuid", nullable: true),
                    verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    replaces_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rejected_reason = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_party_bank_accounts", x => x.id);
                    table.CheckConstraint("ck_party_bank_accounts_method", "verification_method IS NULL OR verification_method IN ('call_back','bank_letter','document','portal_confirmation')");
                    table.CheckConstraint("ck_party_bank_accounts_status", "status IN ('pending_verification','verified','rejected','inactive')");
                    table.ForeignKey(
                        name: "fk_party_bank_accounts_parties_bank_party_id",
                        column: x => x.bank_party_id,
                        principalSchema: "core",
                        principalTable: "parties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_party_bank_accounts_parties_party_id",
                        column: x => x.party_id,
                        principalSchema: "core",
                        principalTable: "parties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_party_bank_accounts_party_bank_accounts_replaces_id",
                        column: x => x.replaces_id,
                        principalSchema: "core",
                        principalTable: "party_bank_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_party_bank_accounts_bank_party_id",
                schema: "core",
                table: "party_bank_accounts",
                column: "bank_party_id");

            migrationBuilder.CreateIndex(
                name: "ix_party_bank_accounts_party_id_status",
                schema: "core",
                table: "party_bank_accounts",
                columns: new[] { "party_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_party_bank_accounts_replaces_id",
                schema: "core",
                table: "party_bank_accounts",
                column: "replaces_id");

            // ---- 107-C: core.party_duplicate_candidates ----
            migrationBuilder.CreateTable(
                name: "party_duplicate_candidates",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_a_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_b_id = table.Column<Guid>(type: "uuid", nullable: false),
                    match_type = table.Column<string>(type: "text", nullable: false),
                    score = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    reviewed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_party_duplicate_candidates", x => x.id);
                    table.CheckConstraint("ck_party_duplicate_candidates_match", "match_type IN ('tax_id','name_exact','name_similar','phone','iban')");
                    table.CheckConstraint("ck_party_duplicate_candidates_order", "party_a_id < party_b_id");
                    table.CheckConstraint("ck_party_duplicate_candidates_score", "score >= 0 AND score <= 100");
                    table.CheckConstraint("ck_party_duplicate_candidates_status", "status IN ('open','dismissed','merged')");
                });

            migrationBuilder.CreateIndex(
                name: "ux_party_duplicate_candidates_pair",
                schema: "core",
                table: "party_duplicate_candidates",
                columns: new[] { "tenant_id", "party_a_id", "party_b_id", "match_type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_party_duplicate_candidates_tenant_id_status",
                schema: "core",
                table: "party_duplicate_candidates",
                columns: new[] { "tenant_id", "status" });

            // ---- hand-written parts (plan §6 د "Migration" and 107-B / 107-C) ----
            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_bank_accounts");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_duplicate_candidates");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "merge_log");

            // Lowercase expression index for e-mail look-ups.
            migrationBuilder.Sql("""
                CREATE INDEX ix_party_contacts_email
                ON core.party_contacts (tenant_id, lower(email));
                """);

            // 107-B: one row per (party, iban, account number) - NULLs compare as empty.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_bank_accounts_pair
                ON core.party_bank_accounts
                (tenant_id, party_id, coalesce(iban,''), coalesce(account_no_hash,''));
                """);

            // 107-C: merge_log is append-only (architecture rule): UPDATE and DELETE are rejected by the database.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION core.reject_merge_log_mutation() RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'core.merge_log is append-only; % is not permitted.', TG_OP;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trg_merge_log_append_only
                BEFORE UPDATE OR DELETE ON core.merge_log
                FOR EACH ROW EXECUTE FUNCTION core.reject_merge_log_mutation();
                """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_merge_log_append_only ON core.merge_log;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS core.reject_merge_log_mutation();");
            migrationBuilder.Sql("DROP INDEX IF EXISTS core.ix_party_contacts_email;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS core.ux_bank_accounts_pair;");

            migrationBuilder.DropTable(
                name: "party_bank_accounts",
                schema: "core");

            migrationBuilder.DropTable(
                name: "party_duplicate_candidates",
                schema: "core");

            migrationBuilder.DropForeignKey(
                name: "fk_parties_parties_merged_into_id",
                schema: "core",
                table: "parties");

            migrationBuilder.DropForeignKey(
                name: "fk_party_contacts_parties_tenant_id_party_id",
                schema: "core",
                table: "party_contacts");

            migrationBuilder.DropForeignKey(
                name: "fk_party_identifiers_parties_tenant_id_party_id",
                schema: "core",
                table: "party_identifiers");

            migrationBuilder.DropForeignKey(
                name: "fk_party_roles_parties_tenant_id_party_id",
                schema: "core",
                table: "party_roles");

            migrationBuilder.DropIndex(
                name: "ix_party_roles_role_qualification_status",
                schema: "core",
                table: "party_roles");

            migrationBuilder.DropCheckConstraint(
                name: "ck_party_roles_qualification",
                schema: "core",
                table: "party_roles");

            migrationBuilder.DropCheckConstraint(
                name: "ck_party_roles_role",
                schema: "core",
                table: "party_roles");

            migrationBuilder.DropCheckConstraint(
                name: "ck_party_identifiers_type",
                schema: "core",
                table: "party_identifiers");

            migrationBuilder.DropCheckConstraint(
                name: "ck_party_contacts_language",
                schema: "core",
                table: "party_contacts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_party_contacts_type",
                schema: "core",
                table: "party_contacts");

            migrationBuilder.DropIndex(
                name: "ix_parties_merged_into_id",
                schema: "core",
                table: "parties");

            migrationBuilder.DropCheckConstraint(
                name: "ck_parties_block_scope_state",
                schema: "core",
                table: "parties");

            migrationBuilder.DropCheckConstraint(
                name: "ck_parties_merged_target",
                schema: "core",
                table: "parties");

            migrationBuilder.DropCheckConstraint(
                name: "ck_parties_name",
                schema: "core",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "core",
                table: "party_roles");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "core",
                table: "party_roles");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "core",
                table: "party_roles");

            migrationBuilder.DropColumn(
                name: "updated_by",
                schema: "core",
                table: "party_roles");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "core",
                table: "party_identifiers");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "core",
                table: "party_identifiers");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "core",
                table: "party_identifiers");

            migrationBuilder.DropColumn(
                name: "updated_by",
                schema: "core",
                table: "party_identifiers");

            migrationBuilder.RenameIndex(
                name: "ux_party_roles_party_role",
                schema: "core",
                table: "party_roles",
                newName: "ix_party_roles_tenant_id_party_id_role");

            migrationBuilder.RenameIndex(
                name: "ux_party_identifiers_type_normalized",
                schema: "core",
                table: "party_identifiers",
                newName: "ix_party_identifiers_tenant_id_id_type_normalized_value");

            migrationBuilder.RenameIndex(
                name: "ux_parties_tenant_party_no",
                schema: "core",
                table: "parties",
                newName: "ix_parties_tenant_id_party_no");

            migrationBuilder.AlterColumn<DateTime>(
                name: "qualified_until",
                schema: "core",
                table: "party_roles",
                type: "timestamp with time zone",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "valid_to",
                schema: "core",
                table: "party_identifiers",
                type: "timestamp with time zone",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "party_merge_log",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dismissed_duplicate_candidate_count = table.Column<int>(type: "integer", nullable: false),
                    merged_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    merged_by = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    reassigned_bank_account_count = table.Column<int>(type: "integer", nullable: false),
                    reassigned_project_count = table.Column<int>(type: "integer", nullable: false),
                    source_party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_party_no = table.Column<string>(type: "text", nullable: false),
                    target_party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_party_no = table.Column<string>(type: "text", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_party_merge_log", x => x.id);
                    table.CheckConstraint("ck_party_merge_log_dismissed", "dismissed_duplicate_candidate_count >= 0");
                    table.CheckConstraint("ck_party_merge_log_distinct", "source_party_id <> target_party_id");
                    table.CheckConstraint("ck_party_merge_log_reassigned", "reassigned_project_count >= 0");
                    table.CheckConstraint("ck_party_merge_log_reassigned_accounts", "reassigned_bank_account_count >= 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_party_contacts_tenant_id_email",
                schema: "core",
                table: "party_contacts",
                columns: new[] { "tenant_id", "email" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_parties_block_state",
                schema: "core",
                table: "parties",
                sql: "(status = 'blocked' AND block_scope IS NOT NULL AND block_reason_code IS NOT NULL AND blocked_at IS NOT NULL AND blocked_by IS NOT NULL) OR (status <> 'blocked' AND block_scope IS NULL AND block_reason_code IS NULL AND blocked_at IS NULL AND blocked_by IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_parties_credit_limit",
                schema: "core",
                table: "parties",
                sql: "credit_limit_amount IS NULL OR credit_limit_amount >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_parties_merged_target",
                schema: "core",
                table: "parties",
                sql: "status <> 'merged' OR merged_into_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_parties_name",
                schema: "core",
                table: "parties",
                sql: "name_ar IS NOT NULL OR name_en IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_parties_rating",
                schema: "core",
                table: "parties",
                sql: "rating_score IS NULL OR (rating_score >= 0 AND rating_score <= 100)");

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

            migrationBuilder.AddForeignKey(
                name: "fk_party_contacts_parties_party_id",
                schema: "core",
                table: "party_contacts",
                column: "party_id",
                principalSchema: "core",
                principalTable: "parties",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_party_identifiers_parties_party_id",
                schema: "core",
                table: "party_identifiers",
                column: "party_id",
                principalSchema: "core",
                principalTable: "parties",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_party_roles_parties_party_id",
                schema: "core",
                table: "party_roles",
                column: "party_id",
                principalSchema: "core",
                principalTable: "parties",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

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

            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_bank_accounts");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_duplicate_candidates");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_merge_log");

            migrationBuilder.Sql("""
                INSERT INTO core.party_merge_log (id, tenant_id, source_party_id, target_party_id, source_party_no, target_party_no,
                                                  reason, reassigned_project_count, reassigned_bank_account_count,
                                                  dismissed_duplicate_candidate_count, merged_by, merged_at)
                SELECT m.id, m.tenant_id, m.from_id, m.to_id, pf.party_no, pt.party_no, m.reason,
                       coalesce((m.repointed_counts->>'core.projects.client_party_id')::int, 0), 0, 0, m.merged_by, m.merged_at
                FROM core.merge_log m
                JOIN core.parties pf ON pf.id = m.from_id
                JOIN core.parties pt ON pt.id = m.to_id;
                """);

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

            migrationBuilder.DropTable(
                name: "merge_log",
                schema: "core");

        }
    }
}
