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
/// CSH-201 PostgreSQL proof: the Cash permission migrations insert the Spec 10 §10 codes
/// as project-scoped, remove legacy write codes, and are safe to execute more than once.
/// </summary>
[Collection("PlatformPostgres")]
public sealed class CashPermissionMigrationPostgresTests(PlatformPostgresFixture fixture)
{
    private static readonly string[] CashCodes =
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
    public async Task Migration_OnLegacyData_RemovesLegacyGrantsAndKeepsTenantRole()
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

            var legacy = Permission.Create(Guid.NewGuid(), "cash.receivable.create", "cash",
                "receivable", "create", "Legacy", "Legacy", "Legacy");
            db.Permissions.Add(legacy);
            db.RolePermissions.Add(RolePermission.Create(
                Guid.NewGuid(), tenantIdVo, roleId, legacy.Id, FieldScope.All, now));
            await db.SaveChangesAsync();
        }

        // Run the align migration Up on the populated database.
        var migration = new AlignCashSpecPermissions();
        var builder = new Microsoft.EntityFrameworkCore.Migrations.MigrationBuilder("Npgsql");
        typeof(AlignCashSpecPermissions)
            .GetMethod("Up", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(migration, [builder]);
        var sql = string.Join("\n", builder.Operations
            .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>()
            .Select(op => op.Sql));

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using (var run = conn.CreateCommand())
            {
                run.CommandText = sql;
                await run.ExecuteNonQueryAsync();
            }

            await using (var legacy = conn.CreateCommand())
            {
                legacy.CommandText = """
                    SELECT
                      (SELECT COUNT(*) FROM platform.role_permissions WHERE tenant_id = @tenant AND role_id = @role),
                      (SELECT COUNT(*) FROM platform.permissions WHERE code = 'cash.receivable.create'),
                      (SELECT COUNT(*) FROM platform.roles WHERE id = @role),
                      (SELECT COUNT(*) FROM platform.role_permissions rp
                         JOIN platform.permissions p ON p.id = rp.permission_id
                        WHERE rp.tenant_id = @tenant AND rp.role_id = @role AND p.code = ANY(@codes));
                    """;
                legacy.Parameters.AddWithValue("tenant", tenantId);
                legacy.Parameters.AddWithValue("role", roleId);
                legacy.Parameters.AddWithValue("codes", CashCodes);
                await using var reader = await legacy.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal(CashCodes.Length, reader.GetInt64(0));
                Assert.Equal(0L, reader.GetInt64(1));
                Assert.Equal(1L, reader.GetInt64(2));
                Assert.Equal(CashCodes.Length, reader.GetInt64(3));
            }
        }
    }

    [PostgresFact]
    public async Task Migration_InsertsSpecCashPermissions_AsProjectScoped_AndIsIdempotent()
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
            cmd.Parameters.AddWithValue("codes", CashCodes);
            await using var reader = await cmd.ExecuteReaderAsync();
            var rows = new Dictionary<string, bool>();
            while (await reader.ReadAsync()) rows[reader.GetString(0)] = reader.GetBoolean(1);
            foreach (var code in CashCodes)
            {
                Assert.True(rows.TryGetValue(code, out var scoped), $"Missing permission {code}");
                Assert.True(scoped, $"{code} must be project-scoped");
            }
        }

        await using (var legacy = conn.CreateCommand())
        {
            legacy.CommandText = "SELECT COUNT(*) FROM platform.permissions WHERE code = ANY(@codes);";
            legacy.Parameters.AddWithValue("codes", LegacyCodes);
            Assert.Equal(0L, (long)(await legacy.ExecuteScalarAsync())!);
        }

        var permissionSql = (string)typeof(AlignCashSpecPermissions)
            .GetMethod("BuildPermissionSql", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, null)!;

        // Re-running the migration SQL must not fail or duplicate rows.
        await using (var repeat = conn.CreateCommand())
        {
            repeat.CommandText = permissionSql;
            await repeat.ExecuteNonQueryAsync();
        }

        await using (var count = conn.CreateCommand())
        {
            count.CommandText = "SELECT COUNT(*) FROM platform.permissions WHERE code = ANY(@codes);";
            count.Parameters.AddWithValue("codes", CashCodes);
            Assert.Equal(CashCodes.Length, (long)(await count.ExecuteScalarAsync())!);
        }
    }
}
