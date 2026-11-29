using System.Text;
using Construction.Persistence.Migrations;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Spec 01 §4.3 & §10.2 (PLT-107): RBAC tables (permissions, roles, role_permissions, role_limits, user_roles),
    /// hardened read-only privileges on platform.permissions for role 'app', 46-code catalogue seed,
    /// 16 system-role + grant backfill for existing tenants, and PostgreSQL RLS activation.
    /// </summary>
    public partial class AddRolesAndPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Steps 1-5: Create RBAC tables (RLS not yet active during backfill)
            migrationBuilder.Sql("""
                -- 1. Global Master Permission Catalogue (No tenant_id, No RLS)
                CREATE TABLE IF NOT EXISTS platform.permissions (
                    id                uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
                    code              varchar(150) NOT NULL,
                    module            varchar(64)  NOT NULL,
                    resource          varchar(64)  NOT NULL,
                    action            varchar(64)  NOT NULL,
                    name_ar           varchar(200) NOT NULL,
                    name_en           varchar(200) NOT NULL,
                    description       varchar(500) NOT NULL,
                    is_amount_limited boolean      NOT NULL DEFAULT false,
                    is_project_scoped boolean      NOT NULL DEFAULT false,
                    is_sensitive      boolean      NOT NULL DEFAULT false,
                    min_plan          varchar(32)  NOT NULL DEFAULT 'starter',
                    release           varchar(16)  NOT NULL DEFAULT 'R1',
                    deprecated_at     timestamptz  NULL,
                    created_at        timestamptz  NOT NULL DEFAULT now(),

                    CONSTRAINT uq_permissions_code UNIQUE (code),
                    CONSTRAINT ck_permissions_code_format CHECK (code ~ '^[a-z_]+\.[a-z_]+\.[a-z_]+$'),
                    CONSTRAINT ck_permissions_min_plan CHECK (min_plan IN ('starter', 'growth', 'enterprise')),
                    CONSTRAINT ck_permissions_release CHECK (release IN ('R1', 'R2', 'R3'))
                );

                -- 2. Tenant Roles
                CREATE TABLE IF NOT EXISTS platform.roles (
                    id            uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
                    tenant_id     uuid         NOT NULL REFERENCES platform.tenants(id) ON DELETE CASCADE,
                    code          varchar(100) NOT NULL,
                    name_ar       varchar(200) NOT NULL,
                    name_en       varchar(200) NOT NULL,
                    description   varchar(500) NULL,
                    kind          varchar(16)  NOT NULL DEFAULT 'custom',
                    audience      varchar(16)  NOT NULL DEFAULT 'internal',
                    is_assignable boolean      NOT NULL DEFAULT true,
                    created_at    timestamptz  NOT NULL DEFAULT now(),
                    updated_at    timestamptz  NOT NULL DEFAULT now(),

                    CONSTRAINT ck_roles_kind CHECK (kind IN ('system', 'custom')),
                    CONSTRAINT ck_roles_audience CHECK (audience IN ('internal', 'external')),
                    CONSTRAINT uq_roles_tenant_code UNIQUE (tenant_id, code),
                    CONSTRAINT uq_roles_tenant_id UNIQUE (tenant_id, id)
                );

                CREATE INDEX IF NOT EXISTS ix_roles_tenant_kind ON platform.roles (tenant_id, kind);

                -- 3. Role Permission Grants
                CREATE TABLE IF NOT EXISTS platform.role_permissions (
                    id            uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
                    tenant_id     uuid        NOT NULL,
                    role_id       uuid        NOT NULL,
                    permission_id uuid        NOT NULL REFERENCES platform.permissions(id) ON DELETE CASCADE,
                    field_scope   varchar(16) NOT NULL DEFAULT 'all',
                    created_at    timestamptz NOT NULL DEFAULT now(),

                    CONSTRAINT ck_role_permissions_field_scope CHECK (field_scope IN ('all', 'own')),
                    CONSTRAINT uq_role_permissions_tenant_role_perm UNIQUE (tenant_id, role_id, permission_id),
                    CONSTRAINT fk_role_permissions_roles FOREIGN KEY (tenant_id, role_id)
                        REFERENCES platform.roles(tenant_id, id) ON DELETE CASCADE
                );

                CREATE INDEX IF NOT EXISTS ix_role_permissions_permission_id ON platform.role_permissions (permission_id);
                CREATE INDEX IF NOT EXISTS ix_role_permissions_tenant_perm ON platform.role_permissions (tenant_id, permission_id);

                -- 4. Role Financial Approval Limits
                CREATE TABLE IF NOT EXISTS platform.role_limits (
                    id           uuid          PRIMARY KEY DEFAULT gen_random_uuid(),
                    tenant_id    uuid          NOT NULL,
                    role_id      uuid          NOT NULL,
                    record_type  varchar(150)  NOT NULL,
                    max_amount   numeric(18,4) NOT NULL,
                    is_unlimited boolean       NOT NULL DEFAULT false,
                    currency     char(3)       NOT NULL,

                    CONSTRAINT ck_role_limits_max_amount CHECK (max_amount >= 0),
                    CONSTRAINT uq_role_limits_tenant_role_record UNIQUE (tenant_id, role_id, record_type),
                    CONSTRAINT fk_role_limits_roles FOREIGN KEY (tenant_id, role_id)
                        REFERENCES platform.roles(tenant_id, id) ON DELETE CASCADE
                );

                -- 5. User Role Assignments
                CREATE TABLE IF NOT EXISTS platform.user_roles (
                    id          uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
                    tenant_id   uuid        NOT NULL,
                    user_id     uuid        NOT NULL,
                    role_id     uuid        NOT NULL,
                    valid_from  date        NULL,
                    valid_to    date        NULL,
                    assigned_at timestamptz NOT NULL DEFAULT now(),
                    assigned_by uuid        NULL,

                    CONSTRAINT ck_user_roles_valid_dates CHECK (valid_to IS NULL OR valid_from IS NULL OR valid_to >= valid_from),
                    CONSTRAINT uq_user_roles_user_role UNIQUE (user_id, role_id),
                    -- ON DELETE RESTRICT prevents silently cascading away active, scheduled, or expired assignments
                    CONSTRAINT fk_user_roles_roles FOREIGN KEY (tenant_id, role_id)
                        REFERENCES platform.roles(tenant_id, id) ON DELETE RESTRICT,
                    CONSTRAINT fk_user_roles_users FOREIGN KEY (tenant_id, user_id)
                        REFERENCES platform.users(tenant_id, id) ON DELETE CASCADE,
                    -- Composite FK under PostgreSQL MATCH SIMPLE: allows assigned_by IS NULL while enforcing same-tenant when non-NULL
                    CONSTRAINT fk_user_roles_assigned_by FOREIGN KEY (tenant_id, assigned_by)
                        REFERENCES platform.users(tenant_id, id) ON DELETE RESTRICT
                );

                CREATE INDEX IF NOT EXISTS ix_user_roles_tenant_id_assigned_by ON platform.user_roles (tenant_id, assigned_by);
                CREATE INDEX IF NOT EXISTS ix_user_roles_tenant_role ON platform.user_roles (tenant_id, role_id);
                CREATE INDEX IF NOT EXISTS ix_user_roles_tenant_user_active ON platform.user_roles (tenant_id, user_id, valid_from, valid_to);
                """);

            // Step 6: Hardened runtime privileges — app receives SELECT ONLY on platform.permissions
            migrationBuilder.Sql("""
                GRANT USAGE ON SCHEMA platform TO app;

                REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON TABLE platform.permissions FROM app;
                GRANT SELECT ON TABLE platform.permissions TO app;

                GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE
                    platform.roles,
                    platform.role_permissions,
                    platform.role_limits,
                    platform.user_roles
                TO app;
                """);

            // Step 7: Seed 46 official permissions via non-destructive upsert (never clears deprecated_at)
            migrationBuilder.Sql(BuildPermissionSeedSql());

            // Step 8: Backfill 16 system roles for all existing tenants
            migrationBuilder.Sql(BuildSystemRolesBackfillSql());

            // Step 9: Backfill authoritative default grants for all existing tenants
            migrationBuilder.Sql(BuildSystemRoleGrantsBackfillSql());

            // Steps 10-13: Activate PostgreSQL Row-Level Security on all 4 tenant-scoped RBAC tables
            migrationBuilder.EnableTenantRowLevelSecurity("platform", "roles");
            migrationBuilder.EnableTenantRowLevelSecurity("platform", "role_permissions");
            migrationBuilder.EnableTenantRowLevelSecurity("platform", "role_limits");
            migrationBuilder.EnableTenantRowLevelSecurity("platform", "user_roles");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DisableTenantRowLevelSecurity("platform", "user_roles");
            migrationBuilder.DisableTenantRowLevelSecurity("platform", "role_limits");
            migrationBuilder.DisableTenantRowLevelSecurity("platform", "role_permissions");
            migrationBuilder.DisableTenantRowLevelSecurity("platform", "roles");

            migrationBuilder.Sql("""
                DROP TABLE IF EXISTS platform.user_roles;
                DROP TABLE IF EXISTS platform.role_limits;
                DROP TABLE IF EXISTS platform.role_permissions;
                DROP TABLE IF EXISTS platform.roles;
                DROP TABLE IF EXISTS platform.permissions;
                """);
        }

        private static string BuildPermissionSeedSql()
        {
            var sb = new StringBuilder();
            sb.AppendLine("INSERT INTO platform.permissions (id, code, module, resource, action, name_ar, name_en, description, is_amount_limited, is_project_scoped, is_sensitive, min_plan, release, deprecated_at, created_at)");
            sb.AppendLine("VALUES");

            for (var i = 0; i < PlatformPermissions.Catalog.Count; i++)
            {
                var p = PlatformPermissions.Catalog[i];
                var comma = i < PlatformPermissions.Catalog.Count - 1 ? "," : string.Empty;
                sb.AppendLine(
                    $"    (gen_random_uuid(), '{Sql(p.Code)}', '{Sql(p.Module)}', '{Sql(p.Resource)}', '{Sql(p.Action)}', '{Sql(p.NameAr)}', '{Sql(p.NameEn)}', '{Sql(p.Description)}', {Bool(p.IsAmountLimited)}, {Bool(p.IsProjectScoped)}, {Bool(p.IsSensitive)}, '{Sql(p.MinPlan)}', '{Sql(p.Release)}', NULL, now()){comma}");
            }

            // Non-destructive upsert: intentionally does NOT update deprecated_at (no silent re-activation)
            sb.AppendLine("""
                ON CONFLICT (code) DO UPDATE
                SET module            = EXCLUDED.module,
                    resource          = EXCLUDED.resource,
                    action            = EXCLUDED.action,
                    name_ar           = EXCLUDED.name_ar,
                    name_en           = EXCLUDED.name_en,
                    description       = EXCLUDED.description,
                    is_amount_limited = EXCLUDED.is_amount_limited,
                    is_project_scoped = EXCLUDED.is_project_scoped,
                    is_sensitive      = EXCLUDED.is_sensitive,
                    min_plan          = EXCLUDED.min_plan,
                    release           = EXCLUDED.release;
                """);

            return sb.ToString();
        }

        private static string BuildSystemRolesBackfillSql()
        {
            var sb = new StringBuilder();
            sb.AppendLine("INSERT INTO platform.roles (id, tenant_id, code, name_ar, name_en, description, kind, audience, is_assignable, created_at, updated_at)");
            sb.AppendLine("SELECT gen_random_uuid(), t.id, v.code, v.name_ar, v.name_en, v.description, 'system', v.audience, v.is_assignable, now(), now()");
            sb.AppendLine("FROM platform.tenants t");
            sb.AppendLine("CROSS JOIN (VALUES");

            for (var i = 0; i < MasterRoleTemplates.All.Count; i++)
            {
                var r = MasterRoleTemplates.All[i];
                var comma = i < MasterRoleTemplates.All.Count - 1 ? "," : string.Empty;
                sb.AppendLine(
                    $"    ('{Sql(r.Code)}', '{Sql(r.NameAr)}', '{Sql(r.NameEn)}', '{Sql(r.Description)}', '{Sql(r.Audience)}', {Bool(r.IsAssignable)}){comma}");
            }

            sb.AppendLine(") AS v(code, name_ar, name_en, description, audience, is_assignable)");
            sb.AppendLine("ON CONFLICT (tenant_id, code) DO NOTHING;");
            return sb.ToString();
        }

        private static string BuildSystemRoleGrantsBackfillSql()
        {
            var pairs = new List<(string RoleCode, string PermissionCode, string FieldScope)>();
            foreach (var role in MasterRoleTemplates.All)
            {
                foreach (var grant in role.Grants)
                {
                    pairs.Add((role.Code, grant.PermissionCode, grant.FieldScope.ToDbValue()));
                }
            }

            var sb = new StringBuilder();
            sb.AppendLine("INSERT INTO platform.role_permissions (id, tenant_id, role_id, permission_id, field_scope, created_at)");
            sb.AppendLine("SELECT gen_random_uuid(), r.tenant_id, r.id, p.id, v.field_scope, now()");
            sb.AppendLine("FROM (VALUES");

            for (var i = 0; i < pairs.Count; i++)
            {
                var (roleCode, permCode, scope) = pairs[i];
                var comma = i < pairs.Count - 1 ? "," : string.Empty;
                sb.AppendLine($"    ('{Sql(roleCode)}', '{Sql(permCode)}', '{Sql(scope)}'){comma}");
            }

            sb.AppendLine(") AS v(role_code, perm_code, field_scope)");
            sb.AppendLine("JOIN platform.roles r ON r.code = v.role_code AND r.kind = 'system'");
            sb.AppendLine("JOIN platform.permissions p ON p.code = v.perm_code");
            sb.AppendLine("ON CONFLICT (tenant_id, role_id, permission_id) DO NOTHING;");
            return sb.ToString();
        }

        private static string Sql(string value) => value.Replace("'", "''", StringComparison.Ordinal);
        private static string Bool(bool value) => value ? "true" : "false";
    }
}
