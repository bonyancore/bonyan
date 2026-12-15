using System.Reflection;
using Construction.Platform.Infrastructure.Persistence.Migrations;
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
