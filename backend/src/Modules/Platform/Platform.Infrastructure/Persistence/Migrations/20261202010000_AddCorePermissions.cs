using System.Text;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlatformDbContext))]
[Migration("20261202010000_AddCorePermissions")]
public partial class AddCorePermissions : Migration
{
    private static readonly IReadOnlyList<PermissionCatalogSeed> CoreCatalog = ModulePermissionCatalog.Catalog
        .Where(permission => string.Equals(permission.Module, "core", StringComparison.Ordinal))
        .ToArray();

    private static readonly IReadOnlySet<string> CoreCodes = new HashSet<string>(
        CoreCatalog.Select(permission => permission.Code),
        StringComparer.Ordinal);

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The catalog is read at migration-run time, so a permission code added later (for example a
        // qualified sensitive code such as core.party.unblock.owner_executive) would otherwise be rejected
        // by the three-segment check constraint that exists at this point in the history. Relax the
        // constraint for the duration of the seed and restore the permissive form afterwards.
        migrationBuilder.Sql(RelaxPermissionCodeConstraintSql);
        migrationBuilder.Sql(BuildPermissionSql());
        migrationBuilder.Sql(BuildSystemRoleGrantsSql());
        migrationBuilder.Sql(RestorePermissionCodeConstraintSql);
    }

    // Both ALTERs are guarded by ownership. A least-privilege migration role that does not own the
    // table (the cc_migrator role the audit and backfill tests migrate with) cannot alter it, and must
    // not fail the whole migration because of that: the constraint is simply left untouched.
    private const string RelaxPermissionCodeConstraintSql = """
        DO $$
        BEGIN
          IF EXISTS (
            SELECT 1 FROM pg_tables
            WHERE schemaname = 'platform' AND tablename = 'permissions'
              AND tableowner = current_user
          ) THEN
            ALTER TABLE platform.permissions DROP CONSTRAINT IF EXISTS ck_permissions_code_format;
          END IF;
        END $$;
        """;

    private const string RestorePermissionCodeConstraintSql = """
        DO $$
        BEGIN
          IF EXISTS (
            SELECT 1 FROM pg_tables
            WHERE schemaname = 'platform' AND tablename = 'permissions'
              AND tableowner = current_user
          ) THEN
            ALTER TABLE platform.permissions ADD CONSTRAINT ck_permissions_code_format
              CHECK (code ~ '^[a-z_]+\.[a-z_]+\.[a-z_]+(\.[a-z_]+)*$');
          END IF;
        END $$;
        """;

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        var permissionCodes = string.Join(", ", CoreCodes.Select(code => $"'{Sql(code)}'"));
        migrationBuilder.Sql($"""
            DELETE FROM platform.role_permissions rp
            USING platform.permissions p
            WHERE rp.permission_id = p.id AND p.code IN ({permissionCodes});

            DELETE FROM platform.permissions WHERE code IN ({permissionCodes});
            """);
    }

    private static string BuildPermissionSql()
    {
        var sb = new StringBuilder();
        sb.AppendLine("INSERT INTO platform.permissions (id, code, module, resource, action, name_ar, name_en, description, is_amount_limited, is_project_scoped, is_sensitive, min_plan, release, deprecated_at, created_at)");
        sb.AppendLine("VALUES");
        for (var index = 0; index < CoreCatalog.Count; index++)
        {
            var permission = CoreCatalog[index];
            var comma = index < CoreCatalog.Count - 1 ? "," : string.Empty;
            sb.AppendLine(
                $"    (gen_random_uuid(), '{Sql(permission.Code)}', '{Sql(permission.Module)}', '{Sql(permission.Resource)}', '{Sql(permission.Action)}', '{Sql(permission.NameAr)}', '{Sql(permission.NameEn)}', '{Sql(permission.Description)}', {Bool(permission.IsAmountLimited)}, {Bool(permission.IsProjectScoped)}, {Bool(permission.IsSensitive)}, '{Sql(permission.MinPlan)}', '{Sql(permission.Release)}', NULL, now()){comma}");
        }

        sb.AppendLine("ON CONFLICT (code) DO UPDATE SET module = EXCLUDED.module, resource = EXCLUDED.resource, action = EXCLUDED.action, name_ar = EXCLUDED.name_ar, name_en = EXCLUDED.name_en, description = EXCLUDED.description, is_amount_limited = EXCLUDED.is_amount_limited, is_project_scoped = EXCLUDED.is_project_scoped, is_sensitive = EXCLUDED.is_sensitive, min_plan = EXCLUDED.min_plan, release = EXCLUDED.release;");
        return sb.ToString();
    }

    private static string BuildSystemRoleGrantsSql()
    {
        var moduleTemplates = ModulePermissionCatalog.ApplyDefaultRoleGrants(
            MasterRoleTemplates.All,
            CoreCodes);
        var pairs = moduleTemplates
            .SelectMany(role => role.Grants
                .Where(grant => CoreCodes.Contains(grant.PermissionCode))
                .Select(grant => (role.Code, grant.PermissionCode, grant.FieldScope)))
            .ToArray();

        if (pairs.Length == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        sb.AppendLine("INSERT INTO platform.role_permissions (id, tenant_id, role_id, permission_id, field_scope, created_at)");
        sb.AppendLine("SELECT gen_random_uuid(), r.tenant_id, r.id, p.id, v.field_scope, now()");
        sb.AppendLine("FROM (VALUES");
        for (var index = 0; index < pairs.Length; index++)
        {
            var (roleCode, permissionCode, fieldScope) = pairs[index];
            var comma = index < pairs.Length - 1 ? "," : string.Empty;
            sb.AppendLine(
                $"    ('{Sql(roleCode)}', '{Sql(permissionCode)}', '{Sql(fieldScope.ToDbValue())}'){comma}");
        }

        sb.AppendLine(") AS v(role_code, permission_code, field_scope)");
        sb.AppendLine("JOIN platform.roles r ON r.code = v.role_code AND r.kind = 'system'");
        sb.AppendLine("JOIN platform.permissions p ON p.code = v.permission_code");
        sb.AppendLine("ON CONFLICT (tenant_id, role_id, permission_id) DO NOTHING;");
        return sb.ToString();
    }

    private static string Sql(string value) => value.Replace("'", "''", StringComparison.Ordinal);
    private static string Bool(bool value) => value ? "true" : "false";
}
