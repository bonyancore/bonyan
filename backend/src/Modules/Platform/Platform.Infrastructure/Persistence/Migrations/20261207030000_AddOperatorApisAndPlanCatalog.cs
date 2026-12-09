using System;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// PLT-111: Adds <c>platform.plans</c> (seeded with starter/growth/enterprise),
    /// extends <c>platform.plan_module_defaults</c> with FK to <c>platform.plans</c>,
    /// replaces hardcoded <c>ck_tenants_plan</c> with <c>fk_tenants_plans_plan_code</c> (<c>ON DELETE RESTRICT</c>),
    /// adds <c>platform.operator_users</c>, <c>platform.operator_role_assignments</c>,
    /// <c>platform.plan_downgrade_reviews</c>, and updates <c>platform.audit_log</c> and
    /// <c>platform.idempotency_keys</c> constraints for <c>operator</c> actors.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261207030000_AddOperatorApisAndPlanCatalog")]
    public partial class AddOperatorApisAndPlanCatalog : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "plans",
                schema: "platform",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name_ar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name_en = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    tier_rank = table.Column<int>(type: "integer", nullable: false),
                    is_available_for_new_subscriptions = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plans", x => x.code);
                    table.CheckConstraint("ck_plans_tier_rank", "tier_rank >= 1");
                });

            migrationBuilder.CreateIndex(
                name: "ix_plans_tier_rank",
                schema: "platform",
                table: "plans",
                column: "tier_rank");

            // Seed the 3 existing Release 1 plans before adding FKs so all existing plan_module_defaults
            // and existing tenants.plan_code rows remain valid and preserved untouched.
            migrationBuilder.Sql("""
                INSERT INTO platform.plans (code, name_ar, name_en, tier_rank, is_available_for_new_subscriptions)
                VALUES
                    ('starter', 'البداية', 'Starter', 1, true),
                    ('growth', 'النمو', 'Growth', 2, true),
                    ('enterprise', 'المؤسسات', 'Enterprise', 3, true)
                ON CONFLICT (code) DO NOTHING;

                ALTER TABLE platform.plan_module_defaults
                    DROP CONSTRAINT IF EXISTS ck_plan_module_defaults_plan;

                ALTER TABLE platform.plan_module_defaults
                    ALTER COLUMN plan_code TYPE character varying(64);

                ALTER TABLE platform.plan_module_defaults
                    DROP CONSTRAINT IF EXISTS fk_plan_module_defaults_plans_plan_code;

                ALTER TABLE platform.plan_module_defaults
                    ADD CONSTRAINT fk_plan_module_defaults_plans_plan_code
                    FOREIGN KEY (plan_code) REFERENCES platform.plans (code) ON DELETE RESTRICT;

                ALTER TABLE platform.tenants
                    DROP CONSTRAINT IF EXISTS ck_tenants_plan;

                ALTER TABLE platform.tenants
                    ALTER COLUMN plan_code TYPE character varying(64);

                ALTER TABLE platform.tenants
                    DROP CONSTRAINT IF EXISTS fk_tenants_plans_plan_code;

                ALTER TABLE platform.tenants
                    ADD CONSTRAINT fk_tenants_plans_plan_code
                    FOREIGN KEY (plan_code) REFERENCES platform.plans (code) ON DELETE RESTRICT;
                """);

            migrationBuilder.CreateTable(
                name: "plan_downgrade_reviews",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    current_plan_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    target_plan_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    requested_by_operator_id = table.Column<Guid>(type: "uuid", nullable: false),
                    confirmed_by_operator_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plan_downgrade_reviews", x => x.id);
                    table.ForeignKey(
                        name: "fk_plan_downgrade_reviews_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "platform",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_plan_downgrade_reviews_tenant",
                schema: "platform",
                table: "plan_downgrade_reviews",
                columns: new[] { "tenant_id", "created_at" });

            migrationBuilder.CreateTable(
                name: "operator_users",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    full_name_ar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    full_name_en = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    password_hash = table.Column<string>(type: "text", nullable: false),
                    mfa_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    mfa_secret_enc = table.Column<byte[]>(type: "bytea", nullable: true),
                    mfa_last_used_step = table.Column<long>(type: "bigint", nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "active"),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_operator_users", x => x.id);
                    table.CheckConstraint("ck_operator_users_status", "status IN ('active', 'deactivated', 'locked')");
                });

            migrationBuilder.CreateIndex(
                name: "ux_operator_users_email",
                schema: "platform",
                table: "operator_users",
                column: "email",
                unique: true);

            migrationBuilder.CreateTable(
                name: "operator_role_assignments",
                schema: "platform",
                columns: table => new
                {
                    operator_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_operator_role_assignments", x => new { x.operator_user_id, x.role_code });
                    table.CheckConstraint(
                        "ck_operator_role_assignments_role",
                        "role_code IN ('super_admin', 'operator_sales', 'operator_support', 'operator_fde', 'operator_finance')");
                    table.ForeignKey(
                        name: "fk_operator_role_assignments_operator_users_operator_user_id",
                        column: x => x.operator_user_id,
                        principalSchema: "platform",
                        principalTable: "operator_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Allow actor_type = 'operator' in audit_log and principal_type = 'operator' in idempotency_keys.
            migrationBuilder.Sql("""
                ALTER TABLE platform.audit_log
                    DROP CONSTRAINT IF EXISTS ck_audit_log_actor_type,
                    ADD CONSTRAINT ck_audit_log_actor_type
                        CHECK (actor_type IN ('user', 'system', 'service', 'job', 'operator'));

                DO $$
                DECLARE
                    v_conname text;
                BEGIN
                    SELECT c.conname INTO v_conname
                    FROM pg_constraint c
                    JOIN pg_class t ON t.oid = c.conrelid
                    JOIN pg_namespace n ON n.oid = t.relnamespace
                    WHERE n.nspname = 'platform'
                      AND t.relname = 'idempotency_keys'
                      AND c.contype = 'c'
                      AND pg_get_constraintdef(c.oid) ILIKE '%principal_type%';

                    IF v_conname IS NOT NULL THEN
                        EXECUTE format('ALTER TABLE platform.idempotency_keys DROP CONSTRAINT %I', v_conname);
                    END IF;

                    ALTER TABLE platform.idempotency_keys
                        ADD CONSTRAINT ck_idempotency_keys_principal_type
                        CHECK (principal_type IN ('user', 'external_user', 'operator'));
                END $$;

                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'app') THEN
                        GRANT SELECT, INSERT, UPDATE ON TABLE platform.plans TO app;
                        GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.plan_module_defaults TO app;
                        GRANT SELECT, INSERT, UPDATE ON TABLE platform.plan_downgrade_reviews TO app;
                        GRANT SELECT, INSERT, UPDATE ON TABLE platform.operator_users TO app;
                        GRANT SELECT, INSERT, DELETE ON TABLE platform.operator_role_assignments TO app;
                        GRANT SELECT, INSERT, UPDATE ON TABLE platform.tenants TO app;
                    END IF;
                END $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE platform.tenants
                    DROP CONSTRAINT IF EXISTS fk_tenants_plans_plan_code;

                ALTER TABLE platform.tenants
                    ADD CONSTRAINT ck_tenants_plan CHECK (plan_code IN ('starter', 'growth', 'enterprise'));

                ALTER TABLE platform.plan_module_defaults
                    DROP CONSTRAINT IF EXISTS fk_plan_module_defaults_plans_plan_code;

                ALTER TABLE platform.plan_module_defaults
                    ADD CONSTRAINT ck_plan_module_defaults_plan CHECK (plan_code IN ('starter', 'growth', 'enterprise'));

                ALTER TABLE platform.audit_log
                    DROP CONSTRAINT IF EXISTS ck_audit_log_actor_type,
                    ADD CONSTRAINT ck_audit_log_actor_type CHECK (actor_type IN ('user', 'system', 'service', 'job'));

                ALTER TABLE platform.idempotency_keys
                    DROP CONSTRAINT IF EXISTS ck_idempotency_keys_principal_type,
                    ADD CONSTRAINT ck_idempotency_keys_principal_type CHECK (principal_type IN ('user', 'external_user'));
                """);

            migrationBuilder.DropTable(
                name: "operator_role_assignments",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "operator_users",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "plan_downgrade_reviews",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "plans",
                schema: "platform");
        }
    }
}
