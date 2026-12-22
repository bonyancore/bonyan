using Npgsql;

namespace Construction.Tenant.Isolation.Tests.Seed;

internal sealed record CloseoutSeedResult(Guid PunchItemId);

internal static class CloseoutTenantSeeder
{
    public static async Task<CloseoutSeedResult> SeedAsync(
        TenantIsolationFixture fixture,
        Guid tenantId,
        Guid actorId,
        Guid projectId,
        Guid workPackageId,
        string marker,
        CancellationToken ct = default)
    {
        var punchItemId = Guid.NewGuid();
        await using var conn = await fixture.OpenAdminConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO closeout.punch_items
                (id, tenant_id, punch_no, project_id, work_package_id, title, description,
                 severity, is_critical, phase, status, created_at, created_by, updated_at, updated_by)
            VALUES
                (@id, @tid, @no, @pid, @wp, @title, 'Seeded punch item',
                 'high', true, 'pre_handover', 'open', now(), @actor, now(), @actor);
            """, conn);
        cmd.Parameters.AddWithValue("id", punchItemId);
        cmd.Parameters.AddWithValue("tid", tenantId);
        cmd.Parameters.AddWithValue("no", $"SNG-{marker[..Math.Min(marker.Length, 8)]}");
        cmd.Parameters.AddWithValue("pid", projectId);
        cmd.Parameters.AddWithValue("wp", workPackageId);
        cmd.Parameters.AddWithValue("title", $"Seeded snag {marker}");
        cmd.Parameters.AddWithValue("actor", actorId);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        return new CloseoutSeedResult(punchItemId);
    }
}
