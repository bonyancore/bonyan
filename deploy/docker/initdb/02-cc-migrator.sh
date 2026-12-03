#!/bin/sh
# PLT-109: Provision least-privilege, non-superuser, NOBYPASSRLS migration/backfill role `cc_migrator`.
# Runs after 01-roles-schemas.sql in /docker-entrypoint-initdb.d/ (lexicographical order).
# Password MUST be supplied via environment variable MIGRATOR_DB_PASSWORD (never hardcoded in source).
# Fails closed if MIGRATOR_DB_PASSWORD is missing or empty so a required migration role is never silently skipped.
set -eu
set +x

if [ -z "${MIGRATOR_DB_PASSWORD:-}" ]; then
  echo "ERROR: MIGRATOR_DB_PASSWORD must be set to provision cc_migrator during PostgreSQL initdb." >&2
  exit 1
fi

# Encode via POSIX shell builtin `printf` piped to `base64` so the secret never appears in any
# external process argv (/proc/<pid>/cmdline) and is immune to SQL quoting/escaping edge cases.
MIGRATOR_PW_B64="$(printf '%s' "$MIGRATOR_DB_PASSWORD" | base64 | tr -d '\r\n')"
if [ -z "$MIGRATOR_PW_B64" ]; then
  echo "ERROR: Failed to encode MIGRATOR_DB_PASSWORD." >&2
  exit 1
fi

# Pipe SQL over stdin to `psql` with zero secret arguments on the command line and
# `SET LOCAL log_statement = 'none'` so credentials are never echoed to PostgreSQL logs.
{
  printf '%s\n' "BEGIN;"
  printf '%s\n' "SET LOCAL log_statement = 'none';"
  printf '%s\n' "DO \$\$"
  printf '%s\n' "DECLARE"
  printf "  v_pw text := convert_from(decode('%s', 'base64'), 'UTF8');\n" "$MIGRATOR_PW_B64"
  printf '%s\n' "BEGIN"
  printf '%s\n' "  IF v_pw IS NULL OR length(v_pw) = 0 THEN"
  printf '%s\n' "    RAISE EXCEPTION 'MIGRATOR_DB_PASSWORD must not be empty.';"
  printf '%s\n' "  END IF;"
  printf '%s\n' "  IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'cc_migrator') THEN"
  printf '%s\n' "    EXECUTE format('CREATE ROLE cc_migrator LOGIN PASSWORD %L NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOINHERIT', v_pw);"
  printf '%s\n' "  END IF;"
  printf '%s\n' "END \$\$;"
  printf '%s\n' "COMMIT;"
  cat <<'SQL'
-- Defensive schema prerequisite (normally created by 01-roles-schemas.sql).
CREATE SCHEMA IF NOT EXISTS platform;

-- Narrowest schema privileges (NO broad ALTER DEFAULT PRIVILEGES ... TO app).
GRANT USAGE, CREATE ON SCHEMA platform TO cc_migrator;

-- Grant SELECT on platform.tenants when the table already exists (e.g., re-run after EF migrations);
-- during initial empty-DB initdb, platform.tenants is created later by EF migrations and the
-- pre-migration handoff grants SELECT ON TABLE platform.tenants TO cc_migrator alongside audit_log ownership.
DO $$
BEGIN
  IF to_regclass('platform.tenants') IS NOT NULL THEN
    EXECUTE 'GRANT SELECT ON TABLE platform.tenants TO cc_migrator';
  END IF;
END $$;
SQL
} | psql -v ON_ERROR_STOP=1 --username "${POSTGRES_USER:-postgres}" --dbname "${POSTGRES_DB:-construction}"

unset MIGRATOR_PW_B64
