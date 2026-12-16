using System.Reflection;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Platform.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.Catalog;

/// <summary>
/// CSH-201 PostgreSQL proof: the fresh-database chain and the upgrade path both keep the legacy
/// Cash codes with their grants, add the Spec 10 §10 codes as project-scoped, and survive a re-run.
/// </summary>
[Collection("PlatformPostgres")]
public sealed class CashPermissionMigrationPostgresTests(PlatformPostgresFixture fixture)
{
    private static readonly string[] SpecCodes =
    [
        "cash.receivable.view", "cash.receivable.manage",
        "cash.payable.view", "cash.payable.plan", "cash.payable.propose",
        "cash.forecast.view"
    ];

    private static readonly string[] LegacyCodes =
    [
        "cash.receivable.create", "cash.receivable.update",
        "cash.payable.create", "cash.payable.update"
    ];

    [PostgresFact]
    public async Task UpgradePath_KeepsLegacyPermissionAndGrant_AndAddsSpecCodes()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var tenantCode = "legacy-" + tenantId.ToString("N")[..8];
        var tenantIdVo = TenantId.From(tenantId);

        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        await using (var db = new PlatformDbContext(options, new SettableTenantContext()))
        {
            var tenant = Tenant.Create(tenantId, tenantCode, "Legacy", "Legacy", "growth");
            tenant.Activate();
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var role = Role.CreateSystem(roleId, tenantIdVo, "finance_controller",
                "Finance", "Finance", "Legacy finance role", Role.AudienceInternal, true, now);
            db.Roles.Add(role);
            await db.SaveChangesAsync();

            var legacyPermissionId = Guid.NewGuid();
            if (!db.Permissions.Any(p => p.Code == "cash.receivable.create"))
            {
                var legacy = Permission.Create(legacyPermissionId, "cash.receivable.create", "cash",
                    "receivable", "create", "Legacy", "Legacy", "Legacy");
                db.Permissions.Add(legacy);
            }
            await db.SaveChangesAsync();

            legacyPermissionId = db.Permissions.Single(p => p.Code == "cash.receivable.create").Id;
            if (!db.RolePermissions.Any(rp =>
                    rp.TenantId == tenantIdVo && rp.RoleId == roleId && rp.PermissionId == legacyPermissionId))
            {
                db.RolePermissions.Add(RolePermission.Create(
                    Guid.NewGuid(), tenantIdVo, roleId, legacyPermissionId, FieldScope.All, now));
                await db.SaveChangesAsync();
            }
        }

        // Run the align migration Up on the populated database.
        var builder = new Microsoft.EntityFrameworkCore.Migrations.MigrationBuilder("Npgsql");
        typeof(AlignCashSpecPermissions)
            .GetMethod("Up", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(new AlignCashSpecPermissions(), [builder]);
        var sql = string.Join("\n", builder.Operations
            .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>()
            .Select(op => op.Sql));

        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();

        await using (var run = conn.CreateCommand())
        {
            run.CommandText = sql;
            await run.ExecuteNonQueryAsync();
        }

        await using (var check = conn.CreateCommand())
        {
            check.CommandText = """
                SELECT
                  (SELECT COUNT(*) FROM platform.role_permissions WHERE tenant_id = @tenant AND role_id = @role),
                  (SELECT COUNT(*) FROM platform.permissions WHERE code = 'cash.receivable.create'),
                  (SELECT COUNT(*) FROM platform.roles WHERE id = @role),
                  (SELECT COUNT(*) FROM platform.role_permissions rp
                     JOIN platform.permissions p ON p.id = rp.permission_id
                    WHERE rp.tenant_id = @tenant AND rp.role_id = @role AND p.code = ANY(@legacy)),
                  (SELECT COUNT(*) FROM platform.role_permissions rp
                     JOIN platform.permissions p ON p.id = rp.permission_id
                    WHERE rp.tenant_id = @tenant AND rp.role_id = @role AND p.code = ANY(@spec));
                """;
            check.Parameters.AddWithValue("tenant", tenantId);
            check.Parameters.AddWithValue("role", roleId);
            check.Parameters.AddWithValue("legacy", LegacyCodes);
            check.Parameters.AddWithValue("spec", SpecCodes);
            await using var reader = await check.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            // The legacy grant stays and the six Spec 10 grants are added.
            Assert.Equal(7L, reader.GetInt64(0));
            Assert.Equal(1L, reader.GetInt64(1));
            Assert.Equal(1L, reader.GetInt64(2));
            Assert.Equal(1L, reader.GetInt64(3));
            Assert.Equal((long)SpecCodes.Length, reader.GetInt64(4));
        }
    }

    [PostgresFact]
    public async Task FreshChain_SeedsSpecAndLegacyCodes_AndIsIdempotent()
    {
        if (!fixture.Enabled) return;

        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();

        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT code, is_project_scoped FROM platform.permissions
                WHERE code = ANY(@codes) ORDER BY code;
                """;
            cmd.Parameters.AddWithValue("codes", SpecCodes);
            await using var reader = await cmd.ExecuteReaderAsync();
            var rows = new Dictionary<string, bool>();
            while (await reader.ReadAsync()) rows[reader.GetString(0)] = reader.GetBoolean(1);
            foreach (var code in SpecCodes)
            {
                Assert.True(rows.TryGetValue(code, out var scoped), $"Missing permission {code}");
                Assert.True(scoped, $"{code} must be project-scoped");
            }
        }

        await using (var legacy = conn.CreateCommand())
        {
            legacy.CommandText = "SELECT COUNT(*) FROM platform.permissions WHERE code = ANY(@codes);";
            legacy.Parameters.AddWithValue("codes", LegacyCodes);
            Assert.Equal((long)LegacyCodes.Length, (long)(await legacy.ExecuteScalarAsync())!);
        }

        var permissionSql = (string)typeof(AlignCashSpecPermissions)
            .GetMethod("BuildPermissionSql", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, null)!;

        // Re-running the migration SQL must not fail, duplicate rows, or drop the legacy codes.
        await using (var repeat = conn.CreateCommand())
        {
            repeat.CommandText = permissionSql;
            await repeat.ExecuteNonQueryAsync();
        }

        await using (var count = conn.CreateCommand())
        {
            count.CommandText = "SELECT COUNT(*) FROM platform.permissions WHERE code = ANY(@codes);";
            count.Parameters.AddWithValue("codes", SpecCodes);
            Assert.Equal((long)SpecCodes.Length, (long)(await count.ExecuteScalarAsync())!);
        }

        await using (var legacyAfter = conn.CreateCommand())
        {
            legacyAfter.CommandText = "SELECT COUNT(*) FROM platform.permissions WHERE code = ANY(@codes);";
            legacyAfter.Parameters.AddWithValue("codes", LegacyCodes);
            Assert.Equal((long)LegacyCodes.Length, (long)(await legacyAfter.ExecuteScalarAsync())!);
        }
    }
}
