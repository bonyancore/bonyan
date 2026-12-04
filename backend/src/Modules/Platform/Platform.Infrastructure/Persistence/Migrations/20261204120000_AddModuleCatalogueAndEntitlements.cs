using System;
using System.Linq;
using System.Text;
using Construction.Persistence.Migrations;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Platform.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Construction.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// PLT-110: Adds <c>platform.tenants.entitlements_version</c>, the global module catalogue tables
    /// (<c>section_catalog</c>, <c>module_catalog</c>, <c>plan_module_defaults</c>), the tenant-scoped
    /// RLS-protected entitlement tables (<c>tenant_module_entitlements</c>, <c>entitlement_history</c>),
    /// idempotent Release 1 catalogue + plan-default seed, idempotent existing-tenant backfill,
    /// <c>platform.entitlement.read</c> permission seed, and least-privilege <c>app</c> role grants
    /// (Spec 17 §4.1–§4.3, §5.1, §6 BR-CTL-01..08).
    /// </summary>
    [DbContext(typeof(PlatformDbContext))]
    [Migration("20261204120000_AddModuleCatalogueAndEntitlements")]
    public partial class AddModuleCatalogueAndEntitlements : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "entitlements_version",
                schema: "platform",
                table: "tenants",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.CreateTable(
                name: "section_catalog",
                schema: "platform",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name_ar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name_en = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_section_catalog", x => x.code);
                });

            migrationBuilder.CreateIndex(
                name: "ix_section_catalog_sort_order",
                schema: "platform",
                table: "section_catalog",
                column: "sort_order");

            migrationBuilder.CreateTable(
                name: "module_catalog",
                schema: "platform",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    section_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name_ar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name_en = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    depends_on = table.Column<string[]>(type: "text[]", nullable: false, defaultValueSql: "'{}'::text[]"),
                    features = table.Column<string[]>(type: "text[]", nullable: false, defaultValueSql: "'{}'::text[]"),
                    release = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    is_sellable = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_module_catalog", x => x.code);
                    table.CheckConstraint("ck_module_catalog_kind", "kind IN ('foundation', 'module', 'addon')");
                    table.ForeignKey(
                        name: "fk_module_catalog_section_catalog_section_code",
                        column: x => x.section_code,
                        principalSchema: "platform",
                        principalTable: "section_catalog",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_module_catalog_section_code",
                schema: "platform",
                table: "module_catalog",
                column: "section_code");

            migrationBuilder.CreateTable(
                name: "plan_module_defaults",
                schema: "platform",
                columns: table => new
                {
                    plan_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    module_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    included = table.Column<bool>(type: "boolean", nullable: false),
                    limits = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plan_module_defaults", x => new { x.plan_code, x.module_code });
                    table.CheckConstraint("ck_plan_module_defaults_plan", "plan_code IN ('starter', 'growth', 'enterprise')");
                    table.ForeignKey(
                        name: "fk_plan_module_defaults_module_catalog_module_code",
                        column: x => x.module_code,
                        principalSchema: "platform",
                        principalTable: "module_catalog",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tenant_module_entitlements",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    module_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    plan_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    starts_on = table.Column<DateOnly>(type: "date", nullable: false),
                    ends_on = table.Column<DateOnly>(type: "date", nullable: true),
                    limits_override = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    features_add = table.Column<string[]>(type: "text[]", nullable: false, defaultValueSql: "'{}'::text[]"),
                    features_remove = table.Column<string[]>(type: "text[]", nullable: false, defaultValueSql: "'{}'::text[]"),
                    contract_ref = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenant_module_entitlements", x => x.id);
                    table.UniqueConstraint("ak_tenant_module_entitlements_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_tenant_module_entitlements_source", "source IN ('plan', 'addon', 'trial', 'promo', 'manual')");
                    table.CheckConstraint("ck_tenant_module_entitlements_status", "status IN ('trial', 'active', 'read_only', 'suspended')");
                    table.CheckConstraint("ck_tenant_module_entitlements_dates", "ends_on IS NULL OR ends_on >= starts_on");
                    table.ForeignKey(
                        name: "fk_tenant_module_entitlements_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "platform",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tenant_module_entitlements_module_catalog_module_code",
                        column: x => x.module_code,
                        principalSchema: "platform",
                        principalTable: "module_catalog",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "uq_tenant_module_entitlements_tenant_module",
                schema: "platform",
                table: "tenant_module_entitlements",
                columns: new[] { "tenant_id", "module_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tenant_module_entitlements_tenant_status",
                schema: "platform",
                table: "tenant_module_entitlements",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_tenant_module_entitlements_ends_on",
                schema: "platform",
                table: "tenant_module_entitlements",
                column: "ends_on",
                filter: "ends_on IS NOT NULL");

            migrationBuilder.CreateTable(
                name: "entitlement_history",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entitlement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    module_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    previous_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    new_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    plan_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    starts_on = table.Column<DateOnly>(type: "date", nullable: false),
                    ends_on = table.Column<DateOnly>(type: "date", nullable: true),
                    changed_by_operator_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_entitlement_history", x => x.id);
                    table.CheckConstraint("ck_entitlement_history_prev_status", "previous_status IS NULL OR previous_status IN ('trial', 'active', 'read_only', 'suspended')");
                    table.CheckConstraint("ck_entitlement_history_new_status", "new_status IN ('trial', 'active', 'read_only', 'suspended')");
                    table.CheckConstraint("ck_entitlement_history_source", "source IN ('plan', 'addon', 'trial', 'promo', 'manual')");
                    table.ForeignKey(
                        name: "fk_entitlement_history_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "platform",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_entitlement_history_entitlement_tenant_id",
                        columns: x => new { x.tenant_id, x.entitlement_id },
                        principalSchema: "platform",
                        principalTable: "tenant_module_entitlements",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_entitlement_history_tenant_module_at",
                schema: "platform",
                table: "entitlement_history",
                columns: new[] { "tenant_id", "module_code", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_entitlement_history_tenant_entitlement",
                schema: "platform",
                table: "entitlement_history",
                columns: new[] { "tenant_id", "entitlement_id" });

            // Enable tenant RLS on tenant-scoped tables (Spec 17 §4.3)
            migrationBuilder.EnableTenantRowLevelSecurity("platform", "tenant_module_entitlements");
            migrationBuilder.EnableTenantRowLevelSecurity("platform", "entitlement_history");

            // Idempotent Release 1 catalogue seed (6 sections, 10 modules, 30 plan defaults)
            migrationBuilder.Sql(BuildCatalogSeedSql());

            // Idempotent existing-tenant backfill from seeded plan defaults + initial history rows
            migrationBuilder.Sql("""
                INSERT INTO platform.tenant_module_entitlements (
                    id, tenant_id, module_code, source, plan_code, status,
                    starts_on, ends_on, limits_override, features_add, features_remove,
                    contract_ref, reason, created_at, updated_at
                )
                SELECT
                    gen_random_uuid(),
                    t.id,
                    pmd.module_code,
                    'plan',
                    t.plan_code,
                    'active',
                    (now() AT TIME ZONE COALESCE(NULLIF(t.time_zone, ''), 'Africa/Cairo'))::date,
                    NULL,
                    '{}'::jsonb,
                    '{}'::text[],
                    '{}'::text[],
                    NULL,
                    'Initial Release 1 plan backfill (PLT-110)',
                    now(),
                    now()
                FROM platform.tenants t
                JOIN platform.plan_module_defaults pmd
                  ON pmd.plan_code = t.plan_code
                 AND pmd.included = true
                ON CONFLICT (tenant_id, module_code) DO NOTHING;

                INSERT INTO platform.entitlement_history (
                    id, tenant_id, entitlement_id, module_code,
                    previous_status, new_status, source, plan_code,
                    starts_on, ends_on, changed_by_operator_id, reason, at
                )
                SELECT
                    gen_random_uuid(),
                    e.tenant_id,
                    e.id,
                    e.module_code,
                    NULL,
                    e.status,
                    e.source,
                    e.plan_code,
                    e.starts_on,
                    e.ends_on,
                    NULL,
                    e.reason,
                    e.created_at
                FROM platform.tenant_module_entitlements e
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM platform.entitlement_history h
                    WHERE h.entitlement_id = e.id
                );
                """);

            // Seed platform.entitlement.read permission and default grants for tenant_admin & owner_executive
            migrationBuilder.Sql("""
                INSERT INTO platform.permissions (
                    id, code, module, resource, action, name_ar, name_en, description,
                    is_amount_limited, is_project_scoped, is_sensitive, min_plan, release, deprecated_at, created_at
                )
                VALUES (
                    gen_random_uuid(),
                    'platform.entitlement.read',
                    'platform',
                    'entitlement',
                    'read',
                    'عرض اشتراكات الوحدات',
                    'View Module Entitlements',
                    'View tenant module entitlements, effective status, and plan limits',
                    false,
                    false,
                    false,
                    'starter',
                    'R1',
                    NULL,
                    now()
                )
                ON CONFLICT (code) DO UPDATE SET
                    module = EXCLUDED.module,
                    resource = EXCLUDED.resource,
                    action = EXCLUDED.action,
                    name_ar = EXCLUDED.name_ar,
                    name_en = EXCLUDED.name_en,
                    description = EXCLUDED.description,
                    is_amount_limited = EXCLUDED.is_amount_limited,
                    is_project_scoped = EXCLUDED.is_project_scoped,
                    is_sensitive = EXCLUDED.is_sensitive,
                    min_plan = EXCLUDED.min_plan,
                    release = EXCLUDED.release;

                INSERT INTO platform.role_permissions (id, tenant_id, role_id, permission_id, field_scope, created_at)
                SELECT gen_random_uuid(), r.tenant_id, r.id, p.id, 'all', now()
                FROM platform.roles r
                JOIN platform.permissions p ON p.code = 'platform.entitlement.read'
                WHERE r.kind = 'system'
                  AND r.code IN ('tenant_admin', 'owner_executive')
                ON CONFLICT (tenant_id, role_id, permission_id) DO NOTHING;
                """);

            // Least-privilege grants for the runtime app role
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'app') THEN
                        GRANT USAGE ON SCHEMA platform TO app;
                        GRANT SELECT ON TABLE platform.section_catalog TO app;
                        GRANT SELECT ON TABLE platform.module_catalog TO app;
                        GRANT SELECT ON TABLE platform.plan_module_defaults TO app;
                        GRANT SELECT, INSERT, UPDATE ON TABLE platform.tenant_module_entitlements TO app;
                        GRANT SELECT, INSERT ON TABLE platform.entitlement_history TO app;
                    END IF;
                END $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM platform.role_permissions rp
                USING platform.permissions p
                WHERE rp.permission_id = p.id
                  AND p.code = 'platform.entitlement.read';

                DELETE FROM platform.permissions
                WHERE code = 'platform.entitlement.read';
                """);

            migrationBuilder.DropTable(
                name: "entitlement_history",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "tenant_module_entitlements",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "plan_module_defaults",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "module_catalog",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "section_catalog",
                schema: "platform");

            migrationBuilder.DropColumn(
                name: "entitlements_version",
                schema: "platform",
                table: "tenants");
        }

        private static string BuildCatalogSeedSql()
        {
            var sb = new StringBuilder();

            sb.AppendLine("INSERT INTO platform.section_catalog (code, name_ar, name_en, sort_order)");
            sb.AppendLine("VALUES");
            for (var i = 0; i < Release1ModuleCatalog.Sections.Count; i++)
            {
                var s = Release1ModuleCatalog.Sections[i];
                var comma = i < Release1ModuleCatalog.Sections.Count - 1 ? "," : string.Empty;
                sb.AppendLine($"    ('{Sql(s.Code)}', '{Sql(s.NameAr)}', '{Sql(s.NameEn)}', {s.SortOrder}){comma}");
            }
            sb.AppendLine("ON CONFLICT (code) DO UPDATE SET name_ar = EXCLUDED.name_ar, name_en = EXCLUDED.name_en, sort_order = EXCLUDED.sort_order;");
            sb.AppendLine();

            sb.AppendLine("INSERT INTO platform.module_catalog (code, section_code, name_ar, name_en, kind, depends_on, features, release, is_sellable)");
            sb.AppendLine("VALUES");
            for (var i = 0; i < Release1ModuleCatalog.Modules.Count; i++)
            {
                var m = Release1ModuleCatalog.Modules[i];
                var comma = i < Release1ModuleCatalog.Modules.Count - 1 ? "," : string.Empty;
                sb.AppendLine(
                    $"    ('{Sql(m.Code)}', '{Sql(m.SectionCode)}', '{Sql(m.NameAr)}', '{Sql(m.NameEn)}', '{Sql(m.Kind.ToDbValue())}', {SqlTextArray(m.DependsOn)}, {SqlTextArray(m.Features)}, '{Sql(m.Release)}', {(m.IsSellable ? "true" : "false")}){comma}");
            }
            sb.AppendLine("ON CONFLICT (code) DO UPDATE SET section_code = EXCLUDED.section_code, name_ar = EXCLUDED.name_ar, name_en = EXCLUDED.name_en, kind = EXCLUDED.kind, depends_on = EXCLUDED.depends_on, features = EXCLUDED.features, release = EXCLUDED.release, is_sellable = EXCLUDED.is_sellable;");
            sb.AppendLine();

            sb.AppendLine("INSERT INTO platform.plan_module_defaults (plan_code, module_code, included, limits)");
            sb.AppendLine("VALUES");
            for (var i = 0; i < Release1ModuleCatalog.PlanDefaults.Count; i++)
            {
                var d = Release1ModuleCatalog.PlanDefaults[i];
                var comma = i < Release1ModuleCatalog.PlanDefaults.Count - 1 ? "," : string.Empty;
                sb.AppendLine(
                    $"    ('{Sql(d.PlanCode)}', '{Sql(d.ModuleCode)}', {(d.Included ? "true" : "false")}, '{Sql(d.LimitsJson)}'::jsonb){comma}");
            }
            sb.AppendLine("ON CONFLICT (plan_code, module_code) DO UPDATE SET included = EXCLUDED.included, limits = EXCLUDED.limits;");

            return sb.ToString();
        }

        private static string Sql(string value) => value.Replace("'", "''", StringComparison.Ordinal);

        private static string SqlTextArray(string[] items)
        {
            if (items.Length == 0)
            {
                return "'{}'::text[]";
            }

            var escaped = string.Join(", ", items.Select(x => $"'{Sql(x)}'"));
            return $"ARRAY[{escaped}]::text[]";
        }
    }
}
