using System;
using Construction.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserInvitationsAndSinglePlanSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "plan_code",
                schema: "platform",
                table: "tenant_module_entitlements",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "plan_code",
                schema: "platform",
                table: "entitlement_history",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "user_invitations",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "email"),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sent_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    provider_message_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_invitations", x => x.id);
                    table.CheckConstraint("ck_user_invitations_channel", "channel IN ('email')");
                    table.CheckConstraint("ck_user_invitations_sent_count", "sent_count >= 1");
                    table.ForeignKey(
                        name: "fk_user_invitations_tenant_user",
                        columns: x => new { x.tenant_id, x.user_id },
                        principalSchema: "platform",
                        principalTable: "users",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_user_invitations_active_user",
                schema: "platform",
                table: "user_invitations",
                column: "user_id",
                filter: "accepted_at IS NULL AND revoked_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_user_invitations_tenant_id_user_id",
                schema: "platform",
                table: "user_invitations",
                columns: new[] { "tenant_id", "user_id" });

            migrationBuilder.CreateIndex(
                name: "ux_user_invitations_token_hash",
                schema: "platform",
                table: "user_invitations",
                column: "token_hash",
                unique: true);

            // Enable and force tenant Row-Level Security on platform.user_invitations (Spec 01 §6.1 BR-PLT-01).
            migrationBuilder.EnableTenantRowLevelSecurity("platform", "user_invitations");

            // Minimized SECURITY DEFINER lookup/lock function for public invitation acceptance (matches locate_and_lock_refresh_token).
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION platform.locate_and_lock_invitation(p_token_hash text)
                RETURNS TABLE (
                    id uuid,
                    tenant_id uuid,
                    user_id uuid,
                    expires_at timestamptz,
                    accepted_at timestamptz,
                    revoked_at timestamptz
                )
                LANGUAGE sql
                SECURITY DEFINER
                SET search_path = platform, pg_temp
                AS $$
                    SELECT i.id, i.tenant_id, i.user_id, i.expires_at, i.accepted_at, i.revoked_at
                    FROM platform.user_invitations i
                    WHERE i.token_hash = p_token_hash
                    FOR UPDATE;
                $$;

                REVOKE ALL ON FUNCTION platform.locate_and_lock_invitation(text) FROM PUBLIC;

                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'app') THEN
                        GRANT SELECT, INSERT, UPDATE ON TABLE platform.user_invitations TO app;
                        GRANT EXECUTE ON FUNCTION platform.locate_and_lock_invitation(text) TO app;
                    END IF;
                END $$;

                -- Non-destructive single-plan entitlement reconciliation (preserves rows & entitlement_history; zero deletes):
                -- 1. Clear plan default subscription limits to unlimited ("{}").
                UPDATE platform.plan_module_defaults
                SET limits = '{}'::jsonb
                WHERE limits <> '{}'::jsonb;

                -- 2. Reconcile existing entitlement rows for modules included in each tenant's current plan (+ Foundation modules).
                WITH included_targets AS (
                    SELECT t.id AS tenant_id, t.plan_code, m.code AS module_code
                    FROM platform.tenants t
                    CROSS JOIN platform.module_catalog m
                    LEFT JOIN platform.plan_module_defaults pmd
                        ON pmd.plan_code = t.plan_code AND pmd.module_code = m.code
                    WHERE m.kind = 'foundation' OR COALESCE(pmd.included, false) = true
                ),
                to_activate AS (
                    SELECT e.id, e.tenant_id, e.module_code, e.status AS prev_status, e.starts_on, it.plan_code
                    FROM platform.tenant_module_entitlements e
                    JOIN included_targets it
                        ON it.tenant_id = e.tenant_id AND it.module_code = e.module_code
                    WHERE e.status <> 'active'
                       OR e.source <> 'plan'
                       OR e.plan_code IS DISTINCT FROM it.plan_code
                       OR e.ends_on IS NOT NULL
                       OR e.limits_override <> '{}'::jsonb
                ),
                upd_active AS (
                    UPDATE platform.tenant_module_entitlements e
                    SET source = 'plan',
                        plan_code = f.plan_code,
                        status = 'active',
                        ends_on = NULL,
                        limits_override = '{}'::jsonb,
                        updated_at = now()
                    FROM to_activate f
                    WHERE e.id = f.id
                    RETURNING f.id, f.tenant_id, f.module_code, f.prev_status, f.starts_on, f.plan_code
                )
                INSERT INTO platform.entitlement_history
                    (id, tenant_id, entitlement_id, module_code, previous_status, new_status, source, plan_code, starts_on, ends_on, changed_by_operator_id, reason, at)
                SELECT
                    gen_random_uuid(), tenant_id, id, module_code, prev_status, 'active', 'plan', plan_code, starts_on, NULL, NULL,
                    'Reconciled to single-plan model', now()
                FROM upd_active;

                -- 3. Materialize missing rows for modules included in each tenant's current plan (+ Foundation), parent first then history.
                WITH included_targets AS (
                    SELECT t.id AS tenant_id, t.plan_code, m.code AS module_code
                    FROM platform.tenants t
                    CROSS JOIN platform.module_catalog m
                    LEFT JOIN platform.plan_module_defaults pmd
                        ON pmd.plan_code = t.plan_code AND pmd.module_code = m.code
                    WHERE m.kind = 'foundation' OR COALESCE(pmd.included, false) = true
                ),
                inserted_rows AS (
                    INSERT INTO platform.tenant_module_entitlements
                        (id, tenant_id, module_code, source, plan_code, status, starts_on, ends_on, limits_override, features_add, features_remove, contract_ref, reason, created_at, updated_at)
                    SELECT
                        gen_random_uuid(), it.tenant_id, it.module_code, 'plan', it.plan_code, 'active', CURRENT_DATE, NULL,
                        '{}'::jsonb, '{}'::text[], '{}'::text[], NULL, 'Reconciled missing plan module to single-plan model', now(), now()
                    FROM included_targets it
                    LEFT JOIN platform.tenant_module_entitlements e
                        ON e.tenant_id = it.tenant_id AND e.module_code = it.module_code
                    WHERE e.id IS NULL
                    ON CONFLICT (tenant_id, module_code) DO NOTHING
                    RETURNING id, tenant_id, module_code, plan_code, starts_on
                )
                INSERT INTO platform.entitlement_history
                    (id, tenant_id, entitlement_id, module_code, previous_status, new_status, source, plan_code, starts_on, ends_on, changed_by_operator_id, reason, at)
                SELECT
                    gen_random_uuid(), tenant_id, id, module_code, NULL, 'active', 'plan', plan_code, starts_on, NULL, NULL,
                    'Reconciled missing plan module to single-plan model', now()
                FROM inserted_rows;

                -- 4. Suspend existing non-Foundation rows excluded from the tenant's current plan (never deleting rows).
                WITH to_suspend AS (
                    SELECT e.id, e.tenant_id, e.module_code, e.status AS prev_status, e.starts_on, t.plan_code
                    FROM platform.tenant_module_entitlements e
                    JOIN platform.tenants t ON t.id = e.tenant_id
                    JOIN platform.module_catalog m ON m.code = e.module_code
                    LEFT JOIN platform.plan_module_defaults pmd
                        ON pmd.plan_code = t.plan_code AND pmd.module_code = e.module_code
                    WHERE m.kind <> 'foundation'
                      AND COALESCE(pmd.included, false) = false
                      AND (e.status <> 'suspended'
                           OR e.source <> 'plan'
                           OR e.plan_code IS DISTINCT FROM t.plan_code
                           OR e.limits_override <> '{}'::jsonb)
                ),
                upd_suspended AS (
                    UPDATE platform.tenant_module_entitlements e
                    SET source = 'plan',
                        plan_code = f.plan_code,
                        status = 'suspended',
                        ends_on = NULL,
                        limits_override = '{}'::jsonb,
                        updated_at = now()
                    FROM to_suspend f
                    WHERE e.id = f.id
                    RETURNING f.id, f.tenant_id, f.module_code, f.prev_status, f.starts_on, f.plan_code
                )
                INSERT INTO platform.entitlement_history
                    (id, tenant_id, entitlement_id, module_code, previous_status, new_status, source, plan_code, starts_on, ends_on, changed_by_operator_id, reason, at)
                SELECT
                    gen_random_uuid(), tenant_id, id, module_code, prev_status, 'suspended', 'plan', plan_code, starts_on, NULL, NULL,
                    'Reconciled excluded module to single-plan model', now()
                FROM upd_suspended;

                -- 5. Bump entitlements_version for all tenants so entitlement caches invalidate immediately.
                UPDATE platform.tenants
                SET entitlements_version = entitlements_version + 1;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Non-destructive partial rollback: drops invitation objects only.
            // Does not narrow plan_code back to varchar(32) or erase appended entitlement_history rows.
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS platform.locate_and_lock_invitation(text);");

            migrationBuilder.DropTable(
                name: "user_invitations",
                schema: "platform");
        }
    }
}
