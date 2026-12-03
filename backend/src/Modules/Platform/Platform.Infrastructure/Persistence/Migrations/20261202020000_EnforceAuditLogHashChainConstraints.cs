using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// PLT-109 Migration 2 (Contract): verifies all 5 per-tenant hash-chain invariants across
    /// <c>platform.audit_log</c>, restores the unconditional append-only trigger, drops both temporary
    /// backfill RLS policies, enforces <c>NOT NULL</c> + <c>UNIQUE (tenant_id, chain_seq)</c> + genesis
    /// <c>CHECK</c>, and re-asserts least-privilege grants for <c>app</c>.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261202020000_EnforceAuditLogHashChainConstraints")]
    public partial class EnforceAuditLogHashChainConstraints : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    v_owner text;
                    v_force_rls boolean;
                    v_trigger_enabled char;
                    v_tenant record;
                    v_null_count bigint;
                    v_bad_links bigint;
                    v_seq_errors bigint;
                    v_orphan_count bigint;
                BEGIN
                    SELECT pg_get_userbyid(c.relowner), c.relforcerowsecurity
                      INTO v_owner, v_force_rls
                      FROM pg_catalog.pg_class c
                      JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                     WHERE n.nspname = 'platform' AND c.relname = 'audit_log';

                    IF current_user = 'app' OR current_user <> v_owner THEN
                        RAISE EXCEPTION 'Contract migration must run as table owner (%), not %.', v_owner, current_user;
                    END IF;

                    IF pg_has_role('app', current_user, 'MEMBER')
                       OR (NOT (SELECT r.rolsuper FROM pg_catalog.pg_roles r WHERE r.rolname = current_user)
                           AND pg_has_role(current_user, 'app', 'MEMBER')) THEN
                        RAISE EXCEPTION 'Unsafe role membership between app and %.', current_user;
                    END IF;

                    IF NOT v_force_rls THEN
                        RAISE EXCEPTION 'FORCE ROW LEVEL SECURITY must remain enabled on platform.audit_log.';
                    END IF;

                    SELECT t.tgenabled
                      INTO v_trigger_enabled
                      FROM pg_catalog.pg_trigger t
                      JOIN pg_catalog.pg_class c ON c.oid = t.tgrelid
                      JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                     WHERE n.nspname = 'platform' AND c.relname = 'audit_log'
                       AND t.tgname = 'trg_audit_log_append_only'
                       AND NOT t.tgisinternal;

                    IF v_trigger_enabled IS DISTINCT FROM 'O' THEN
                        RAISE EXCEPTION 'trg_audit_log_append_only must be enabled before contracting platform.audit_log.';
                    END IF;

                    -- Detect any orphaned platform.audit_log rows whose tenant_id is absent from platform.tenants
                    -- using a transaction-scoped owner SELECT policy while keeping FORCE RLS enabled.
                    EXECUTE 'DROP POLICY IF EXISTS ti_platform_audit_log_contract_orphan_check ON platform.audit_log';
                    EXECUTE $pol$
                        CREATE POLICY ti_platform_audit_log_contract_orphan_check
                            ON platform.audit_log
                            AS PERMISSIVE
                            FOR SELECT
                            TO CURRENT_USER
                            USING (
                                NOT EXISTS (
                                    SELECT 1 FROM platform.tenants t WHERE t.id = tenant_id
                                )
                            )
                    $pol$;

                    SELECT COUNT(*)
                      INTO v_orphan_count
                      FROM platform.audit_log a
                     WHERE NOT EXISTS (
                         SELECT 1 FROM platform.tenants t WHERE t.id = a.tenant_id
                     );

                    EXECUTE 'DROP POLICY IF EXISTS ti_platform_audit_log_contract_orphan_check ON platform.audit_log';

                    IF v_orphan_count > 0 THEN
                        RAISE EXCEPTION 'Found % orphaned platform.audit_log row(s) whose tenant_id does not exist in platform.tenants. Reconcile orphaned rows before Contract migration.',
                            v_orphan_count;
                    END IF;

                    -- Verify per-tenant chain invariants under FORCE RLS (setting app.tenant_id per tenant).
                    FOR v_tenant IN SELECT id FROM platform.tenants LOOP
                        PERFORM set_config('app.tenant_id', v_tenant.id::text, true);

                        SELECT COUNT(*)
                          INTO v_null_count
                          FROM platform.audit_log
                         WHERE tenant_id = v_tenant.id
                           AND (row_hash IS NULL OR chain_seq IS NULL);

                        IF v_null_count > 0 THEN
                            RAISE EXCEPTION 'Tenant % still has % unhashed audit_log row(s). Run AuditChainBackfillRunner before Contract migration.',
                                v_tenant.id, v_null_count;
                        END IF;

                        SELECT COUNT(*)
                          INTO v_seq_errors
                          FROM (
                              SELECT tenant_id
                                FROM platform.audit_log
                               WHERE tenant_id = v_tenant.id
                               GROUP BY tenant_id
                              HAVING MIN(chain_seq) <> 1
                                  OR MAX(chain_seq) <> COUNT(*)
                                  OR COUNT(DISTINCT chain_seq) <> COUNT(*)
                          ) s;

                        IF v_seq_errors > 0 THEN
                            RAISE EXCEPTION 'Tenant % has non-contiguous chain_seq values in platform.audit_log.', v_tenant.id;
                        END IF;

                        WITH ordered AS (
                            SELECT chain_seq,
                                   prev_hash,
                                   LAG(row_hash) OVER (ORDER BY chain_seq ASC) AS expected_prev_hash
                              FROM platform.audit_log
                             WHERE tenant_id = v_tenant.id
                        )
                        SELECT COUNT(*)
                          INTO v_bad_links
                          FROM ordered
                         WHERE (chain_seq = 1 AND prev_hash IS NOT NULL)
                            OR (chain_seq > 1 AND prev_hash IS DISTINCT FROM expected_prev_hash);

                        IF v_bad_links > 0 THEN
                            RAISE EXCEPTION 'Tenant % has % broken prev_hash link(s) in platform.audit_log.', v_tenant.id, v_bad_links;
                        END IF;
                    END LOOP;
                END $$;

                -- Restore unconditional append-only trigger function.
                CREATE OR REPLACE FUNCTION platform.guard_audit_log()
                RETURNS trigger
                LANGUAGE plpgsql
                SECURITY INVOKER
                SET search_path = pg_catalog, platform
                AS $$
                BEGIN
                    RAISE EXCEPTION 'platform.audit_log is append-only';
                END;
                $$;

                REVOKE ALL ON FUNCTION platform.guard_audit_log() FROM PUBLIC;

                -- Drop temporary owner backfill RLS policies and partial unhashed index.
                DROP POLICY IF EXISTS ti_platform_audit_log_backfill_select ON platform.audit_log;
                DROP POLICY IF EXISTS ti_platform_audit_log_backfill_update ON platform.audit_log;
                DROP INDEX IF EXISTS platform.ix_audit_log_unhashed;

                -- Enforce NOT NULL, genesis CHECK, and UNIQUE (tenant_id, chain_seq).
                ALTER TABLE platform.audit_log
                    ALTER COLUMN chain_seq SET NOT NULL,
                    ALTER COLUMN row_hash SET NOT NULL;

                ALTER TABLE platform.audit_log
                    DROP CONSTRAINT IF EXISTS ck_audit_log_genesis_prev_hash,
                    ADD CONSTRAINT ck_audit_log_genesis_prev_hash
                        CHECK ((chain_seq = 1 AND prev_hash IS NULL)
                               OR (chain_seq > 1 AND prev_hash IS NOT NULL));

                CREATE UNIQUE INDEX IF NOT EXISTS ix_audit_log_tenant_chain_seq
                    ON platform.audit_log (tenant_id, chain_seq);

                -- Re-assert strict least-privilege grants (PUBLIC revoked; app has SELECT, INSERT only).
                REVOKE ALL ON TABLE platform.audit_log FROM PUBLIC;
                GRANT SELECT, INSERT ON TABLE platform.audit_log TO app;
                REVOKE UPDATE, DELETE, TRUNCATE ON TABLE platform.audit_log FROM app;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP INDEX IF EXISTS platform.ix_audit_log_tenant_chain_seq;

                ALTER TABLE platform.audit_log
                    DROP CONSTRAINT IF EXISTS ck_audit_log_genesis_prev_hash,
                    ALTER COLUMN row_hash DROP NOT NULL,
                    ALTER COLUMN chain_seq DROP NOT NULL;

                CREATE INDEX IF NOT EXISTS ix_audit_log_unhashed
                    ON platform.audit_log (tenant_id, at ASC, id ASC)
                    WHERE row_hash IS NULL;
                """);
        }
    }
}

