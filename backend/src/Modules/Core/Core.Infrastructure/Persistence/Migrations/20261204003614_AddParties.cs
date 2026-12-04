using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddParties : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "parties",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_no = table.Column<string>(type: "text", nullable: false),
                    party_kind = table.Column<string>(type: "text", nullable: false),
                    name_ar = table.Column<string>(type: "text", nullable: true),
                    name_en = table.Column<string>(type: "text", nullable: true),
                    legal_name = table.Column<string>(type: "text", nullable: true),
                    normalized_name = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    merged_into_id = table.Column<Guid>(type: "uuid", nullable: true),
                    country_code = table.Column<string>(type: "text", nullable: false),
                    city = table.Column<string>(type: "text", nullable: true),
                    governorate = table.Column<string>(type: "text", nullable: true),
                    address = table.Column<string>(type: "text", nullable: true),
                    website = table.Column<string>(type: "text", nullable: true),
                    default_currency = table.Column<string>(type: "text", nullable: true),
                    payment_terms_days = table.Column<int>(type: "integer", nullable: true),
                    credit_limit_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    block_scope = table.Column<string>(type: "text", nullable: true),
                    block_reason_code = table.Column<string>(type: "text", nullable: true),
                    blocked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    blocked_by = table.Column<Guid>(type: "uuid", nullable: true),
                    rating_score = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    rating_as_of = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_parties", x => x.id);
                    table.UniqueConstraint("ak_parties_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_parties_block_reason", "block_reason_code IS NULL OR block_reason_code IN ('poor_performance','legal','fraud_suspected','documents_expired','client_request','other')");
                    table.CheckConstraint("ck_parties_block_scope", "block_scope IS NULL OR block_scope IN ('new_orders','all')");
                    table.CheckConstraint("ck_parties_block_state", "(status = 'blocked' AND block_scope IS NOT NULL AND block_reason_code IS NOT NULL AND blocked_at IS NOT NULL AND blocked_by IS NOT NULL) OR (status <> 'blocked' AND block_scope IS NULL AND block_reason_code IS NULL AND blocked_at IS NULL AND blocked_by IS NULL)");
                    table.CheckConstraint("ck_parties_credit_limit", "credit_limit_amount IS NULL OR credit_limit_amount >= 0");
                    table.CheckConstraint("ck_parties_kind", "party_kind IN ('company','individual_business')");
                    table.CheckConstraint("ck_parties_merged_target", "status <> 'merged' OR merged_into_id IS NOT NULL");
                    table.CheckConstraint("ck_parties_name", "name_ar IS NOT NULL OR name_en IS NOT NULL");
                    table.CheckConstraint("ck_parties_payment_terms", "payment_terms_days IS NULL OR payment_terms_days >= 0");
                    table.CheckConstraint("ck_parties_rating", "rating_score IS NULL OR (rating_score >= 0 AND rating_score <= 100)");
                    table.CheckConstraint("ck_parties_status", "status IN ('pending_review','active','blocked','inactive','merged')");
                });

            migrationBuilder.CreateTable(
                name: "party_contacts",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    full_name = table.Column<string>(type: "text", nullable: false),
                    job_title = table.Column<string>(type: "text", nullable: true),
                    contact_type = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "text", nullable: true),
                    phone = table.Column<string>(type: "text", nullable: true),
                    whatsapp_phone = table.Column<string>(type: "text", nullable: true),
                    language = table.Column<string>(type: "text", nullable: false),
                    is_primary = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_party_contacts", x => x.id);
                    table.ForeignKey(
                        name: "fk_party_contacts_parties_party_id",
                        column: x => x.party_id,
                        principalSchema: "core",
                        principalTable: "parties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "party_identifiers",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id_type = table.Column<string>(type: "text", nullable: false),
                    value = table.Column<string>(type: "text", nullable: false),
                    normalized_value = table.Column<string>(type: "text", nullable: false),
                    issued_by = table.Column<string>(type: "text", nullable: true),
                    valid_to = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    file_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_party_identifiers", x => x.id);
                    table.ForeignKey(
                        name: "fk_party_identifiers_parties_party_id",
                        column: x => x.party_id,
                        principalSchema: "core",
                        principalTable: "parties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "party_roles",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "text", nullable: false),
                    qualification_status = table.Column<string>(type: "text", nullable: false),
                    qualified_until = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    qualified_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    qualified_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_party_roles", x => x.id);
                    table.ForeignKey(
                        name: "fk_party_roles_parties_party_id",
                        column: x => x.party_id,
                        principalSchema: "core",
                        principalTable: "parties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_parties_tenant_id_normalized_name",
                schema: "core",
                table: "parties",
                columns: new[] { "tenant_id", "normalized_name" });

            migrationBuilder.CreateIndex(
                name: "ix_parties_tenant_id_party_no",
                schema: "core",
                table: "parties",
                columns: new[] { "tenant_id", "party_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_parties_tenant_id_status",
                schema: "core",
                table: "parties",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_party_contacts_party_id",
                schema: "core",
                table: "party_contacts",
                column: "party_id");

            migrationBuilder.CreateIndex(
                name: "ix_party_contacts_tenant_id_email",
                schema: "core",
                table: "party_contacts",
                columns: new[] { "tenant_id", "email" });

            migrationBuilder.CreateIndex(
                name: "ix_party_contacts_tenant_id_party_id",
                schema: "core",
                table: "party_contacts",
                columns: new[] { "tenant_id", "party_id" });

            migrationBuilder.CreateIndex(
                name: "ix_party_identifiers_party_id",
                schema: "core",
                table: "party_identifiers",
                column: "party_id");

            migrationBuilder.CreateIndex(
                name: "ix_party_identifiers_tenant_id_id_type_normalized_value",
                schema: "core",
                table: "party_identifiers",
                columns: new[] { "tenant_id", "id_type", "normalized_value" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_party_identifiers_tenant_id_party_id",
                schema: "core",
                table: "party_identifiers",
                columns: new[] { "tenant_id", "party_id" });

            migrationBuilder.CreateIndex(
                name: "ix_party_identifiers_valid_to",
                schema: "core",
                table: "party_identifiers",
                column: "valid_to");

            migrationBuilder.CreateIndex(
                name: "ix_party_roles_party_id",
                schema: "core",
                table: "party_roles",
                column: "party_id");

            migrationBuilder.CreateIndex(
                name: "ix_party_roles_tenant_id_party_id_role",
                schema: "core",
                table: "party_roles",
                columns: new[] { "tenant_id", "party_id", "role" },
                unique: true);

            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS pg_trgm;");
            migrationBuilder.Sql("CREATE INDEX ix_parties_normalized_name_trgm ON core.parties USING gin (normalized_name gin_trgm_ops);");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "parties");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_roles");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_identifiers");
            migrationBuilder.EnableTenantRowLevelSecurity("core", "party_contacts");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS core.ix_parties_normalized_name_trgm;");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "party_contacts");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "party_identifiers");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "party_roles");
            migrationBuilder.DisableTenantRowLevelSecurity("core", "parties");

            migrationBuilder.DropTable(
                name: "party_contacts",
                schema: "core");

            migrationBuilder.DropTable(
                name: "party_identifiers",
                schema: "core");

            migrationBuilder.DropTable(
                name: "party_roles",
                schema: "core");

            migrationBuilder.DropTable(
                name: "parties",
                schema: "core");
        }
    }
}
