using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// PLT-109 Migration 1 (Expand): additively extends <c>platform.audit_log</c> while preserving all
    /// 12 existing columns, installs separate PostgreSQL 17 temporary owner backfill RLS policies
    /// (<c>FOR SELECT</c> and <c>FOR UPDATE</c> while keeping <c>FORCE ROW LEVEL SECURITY</c> enabled),
    /// and updates <c>platform.guard_audit_log()</c> (<c>SECURITY INVOKER</c>) to guard all 18 immutable
    /// non-chain columns during Option B C# backfill.
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261202010000_AddAuditLogHashChainColumns")]
    public partial class AddAuditLogHashChainColumns : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    v_owner text;
                BEGIN
                    SELECT pg_get_userbyid(c.relowner)
                      INTO v_owner
                      FROM pg_catalog.pg_class c
                      JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                     WHERE n.nspname = 'platform' AND c.relname = 'audit_log';

                    IF v_owner IS NULL THEN
                        RAISE EXCEPTION 'platform.audit_log does not exist.';
                    END IF;

                    IF current_user = 'app' THEN
                        RAISE EXCEPTION 'Migration cannot execute as application role app.';
                    END IF;

                    IF current_user <> v_owner THEN
                        RAISE EXCEPTION 'Migration role % is not the owner (%) of platform.audit_log.', current_user, v_owner;
                    END IF;

                    -- Bidirectional role-membership guard:
                    -- 1) app must NEVER be a member of current_user.
                    -- 2) non-superuser current_user (cc_migrator) must NEVER be a member of app
                    --    (in PostgreSQL, pg_has_role(superuser, any_role, 'MEMBER') is always true).
                    IF pg_has_role('app', current_user, 'MEMBER')
                       OR (NOT (SELECT r.rolsuper FROM pg_catalog.pg_roles r WHERE r.rolname = current_user)
                           AND pg_has_role(current_user, 'app', 'MEMBER')) THEN
                        RAISE EXCEPTION 'Unsafe role membership between app and %.', current_user;
                    END IF;
                END $$;

                ALTER TABLE platform.audit_log
                    ADD COLUMN IF NOT EXISTS module_code text NOT NULL DEFAULT 'platform',
                    ADD COLUMN IF NOT EXISTS project_id uuid NULL,
                    ADD COLUMN IF NOT EXISTS actor_type text NOT NULL DEFAULT 'user',
                    ADD COLUMN IF NOT EXISTS changed_fields text[] NULL,
                    ADD COLUMN IF NOT EXISTS user_agent text NULL,
                    ADD COLUMN IF NOT EXISTS chain_seq bigint NULL,
                    ADD COLUMN IF NOT EXISTS prev_hash bytea NULL,
                    ADD COLUMN IF NOT EXISTS row_hash bytea NULL,
                    ADD COLUMN IF NOT EXISTS hash_version smallint NOT NULL DEFAULT 1;

                ALTER TABLE platform.audit_log
                    DROP CONSTRAINT IF EXISTS ck_audit_log_actor_type,
                    ADD CONSTRAINT ck_audit_log_actor_type
                        CHECK (actor_type IN ('user', 'system', 'service', 'job'));

                ALTER TABLE platform.audit_log
                    DROP CONSTRAINT IF EXISTS ck_audit_log_prev_hash_len,
                    ADD CONSTRAINT ck_audit_log_prev_hash_len
                        CHECK (prev_hash IS NULL OR octet_length(prev_hash) = 32);

                ALTER TABLE platform.audit_log
                    DROP CONSTRAINT IF EXISTS ck_audit_log_row_hash_len,
                    ADD CONSTRAINT ck_audit_log_row_hash_len
                        CHECK (row_hash IS NULL OR octet_length(row_hash) = 32);

                ALTER TABLE platform.audit_log
                    DROP CONSTRAINT IF EXISTS ck_audit_log_hash_version,
                    ADD CONSTRAINT ck_audit_log_hash_version
                        CHECK (hash_version >= 1);

                CREATE INDEX IF NOT EXISTS ix_audit_log_tenant_at_id
                    ON platform.audit_log (tenant_id, at DESC, id DESC);

                CREATE INDEX IF NOT EXISTS ix_audit_log_tenant_project
                    ON platform.audit_log (tenant_id, project_id, at DESC, id DESC)
                    WHERE project_id IS NOT NULL;

                CREATE INDEX IF NOT EXISTS ix_audit_log_unhashed
                    ON platform.audit_log (tenant_id, at ASC, id ASC)
                    WHERE row_hash IS NULL;

                -- Separate valid PostgreSQL 17 temporary backfill RLS policies (FORCE RLS remains enabled).
                DROP POLICY IF EXISTS ti_platform_audit_log_backfill_select ON platform.audit_log;
                CREATE POLICY ti_platform_audit_log_backfill_select
                    ON platform.audit_log
                    AS PERMISSIVE
                    FOR SELECT
                    TO CURRENT_USER
                    USING (
                        tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid
                    );

                DROP POLICY IF EXISTS ti_platform_audit_log_backfill_update ON platform.audit_log;
                CREATE POLICY ti_platform_audit_log_backfill_update
                    ON platform.audit_log
                    AS PERMISSIVE
                    FOR UPDATE
                    TO CURRENT_USER
                    USING (
                        tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid
                        AND row_hash IS NULL
                        AND chain_seq IS NULL
                    )
                    WITH CHECK (
                        tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid
                        AND row_hash IS NOT NULL
                        AND octet_length(row_hash) = 32
                        AND chain_seq IS NOT NULL
                        AND chain_seq >= 1
                        AND ((chain_seq = 1 AND prev_hash IS NULL)
                             OR (chain_seq > 1 AND prev_hash IS NOT NULL AND octet_length(prev_hash) = 32))
                    );

                -- Guarded append-only trigger (SECURITY INVOKER, pinned search_path, all 18 immutable columns).
                CREATE OR REPLACE FUNCTION platform.guard_audit_log()
                RETURNS trigger
                LANGUAGE plpgsql
                SECURITY INVOKER
                SET search_path = pg_catalog, platform
                AS $$
                DECLARE
                    v_table_owner text;
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'platform.audit_log is append-only';
                    END IF;

                    SELECT pg_get_userbyid(c.relowner)
                      INTO v_table_owner
                      FROM pg_catalog.pg_class c
                     WHERE c.oid = TG_RELID;

                    IF TG_OP = 'UPDATE'
                       AND current_user <> 'app'
                       AND current_user = v_table_owner
                       AND NOT pg_has_role('app', current_user, 'MEMBER')
                       AND NOT (
                           NOT (SELECT r.rolsuper FROM pg_catalog.pg_roles r WHERE r.rolname = current_user)
                           AND pg_has_role(current_user, 'app', 'MEMBER')
                       )
                       AND OLD.row_hash IS NULL
                       AND OLD.chain_seq IS NULL
                       AND OLD.prev_hash IS NULL
                       AND NEW.row_hash IS NOT NULL
                       AND octet_length(NEW.row_hash) = 32
                       AND NEW.chain_seq IS NOT NULL
                       AND NEW.chain_seq >= 1
                       AND ((NEW.chain_seq = 1 AND NEW.prev_hash IS NULL)
                            OR (NEW.chain_seq > 1 AND NEW.prev_hash IS NOT NULL AND octet_length(NEW.prev_hash) = 32))
                       -- All 18 immutable non-chain columns explicitly enumerated:
                       AND NEW.id             IS NOT DISTINCT FROM OLD.id
                       AND NEW.tenant_id      IS NOT DISTINCT FROM OLD.tenant_id
                       AND NEW.at             IS NOT DISTINCT FROM OLD.at
                       AND NEW.user_id        IS NOT DISTINCT FROM OLD.user_id
                       AND NEW.entity_type    IS NOT DISTINCT FROM OLD.entity_type
                       AND NEW.entity_id      IS NOT DISTINCT FROM OLD.entity_id
                       AND NEW.action         IS NOT DISTINCT FROM OLD.action
                       AND NEW.before         IS NOT DISTINCT FROM OLD.before
                       AND NEW.after          IS NOT DISTINCT FROM OLD.after
                       AND NEW.reason         IS NOT DISTINCT FROM OLD.reason
                       AND NEW.ip_address     IS NOT DISTINCT FROM OLD.ip_address
                       AND NEW.correlation_id IS NOT DISTINCT FROM OLD.correlation_id
                       AND NEW.module_code    IS NOT DISTINCT FROM OLD.module_code
                       AND NEW.project_id     IS NOT DISTINCT FROM OLD.project_id
                       AND NEW.actor_type     IS NOT DISTINCT FROM OLD.actor_type
                       AND NEW.changed_fields IS NOT DISTINCT FROM OLD.changed_fields
                       AND NEW.user_agent     IS NOT DISTINCT FROM OLD.user_agent
                       AND NEW.hash_version   IS NOT DISTINCT FROM OLD.hash_version
                    THEN
                        RETURN NEW;
                    END IF;

                    RAISE EXCEPTION 'platform.audit_log is append-only';
                END;
                $$;

                REVOKE ALL ON FUNCTION platform.guard_audit_log() FROM PUBLIC;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP POLICY IF EXISTS ti_platform_audit_log_backfill_select ON platform.audit_log;
                DROP POLICY IF EXISTS ti_platform_audit_log_backfill_update ON platform.audit_log;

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

                DROP INDEX IF EXISTS platform.ix_audit_log_unhashed;
                DROP INDEX IF EXISTS platform.ix_audit_log_tenant_project;
                DROP INDEX IF EXISTS platform.ix_audit_log_tenant_at_id;

                ALTER TABLE platform.audit_log
                    DROP CONSTRAINT IF EXISTS ck_audit_log_hash_version,
                    DROP CONSTRAINT IF EXISTS ck_audit_log_row_hash_len,
                    DROP CONSTRAINT IF EXISTS ck_audit_log_prev_hash_len,
                    DROP CONSTRAINT IF EXISTS ck_audit_log_actor_type,
                    DROP COLUMN IF EXISTS hash_version,
                    DROP COLUMN IF EXISTS row_hash,
                    DROP COLUMN IF EXISTS prev_hash,
                    DROP COLUMN IF EXISTS chain_seq,
                    DROP COLUMN IF EXISTS user_agent,
                    DROP COLUMN IF EXISTS changed_fields,
                    DROP COLUMN IF EXISTS actor_type,
                    DROP COLUMN IF EXISTS project_id,
                    DROP COLUMN IF EXISTS module_code;
                """);
        }
    }
}

