using Construction.Platform.Core.Application.Outbox;
using Construction.Platform.Infrastructure.Application;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests;

/// <summary>
/// PLT-204: Proves the dead-letter replay/discard lifecycle on a real PostgreSQL database.
/// BR-PLT-63: discard requires a note.
/// Spec 01 §4.5: resolution = open → replayed/discarded; a second action is 409 (AlreadyResolved).
/// </summary>
[Collection("PlatformPostgres")]
public sealed class DeadLetterServicePostgresTests(PlatformPostgresFixture fixture)
{
    // ── helpers ──────────────────────────────────────────────────────────────

    private DeadLetterService BuildService()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AdminConnectionString
            })
            .Build();

        return new DeadLetterService(config, new Construction.Kernel.SystemClock());
    }

    private async Task<Guid> InsertDeadLetterAsync(Guid tenantId)
    {
        var id = Guid.NewGuid();
        var originalEventId = Guid.NewGuid();
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();

        // Set tenant for RLS
        await using var setTenant = conn.CreateCommand();
        setTenant.CommandText = $"SET LOCAL app.tenant_id = '{tenantId}';";

        await using var tx = await conn.BeginTransactionAsync();
        await using var tenantCmd = conn.CreateCommand();
        tenantCmd.Transaction = tx;
        tenantCmd.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
        tenantCmd.Parameters.AddWithValue("tid", tenantId.ToString());
        await tenantCmd.ExecuteNonQueryAsync();

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO platform.outbox_dead
                (id, original_event_id, tenant_id, type, payload, aggregate_type, aggregate_id,
                 aggregate_version, attempts, dead_at, resolution)
            VALUES
                (@id, @originalEventId, @tenantId, 'test.event.v1', '{}', 'TestAggregate', @aggregateId,
                 1, 1, now(), 'open');
            """;
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("originalEventId", originalEventId);
        cmd.Parameters.AddWithValue("tenantId", tenantId);
        cmd.Parameters.AddWithValue("aggregateId", Guid.NewGuid());
        await cmd.ExecuteNonQueryAsync();
        await tx.CommitAsync();

        return id;
    }

    private async Task<string?> GetResolutionAsync(Guid tenantId, Guid deadId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();

        await using var tx = await conn.BeginTransactionAsync();
        await using var tenantCmd = conn.CreateCommand();
        tenantCmd.Transaction = tx;
        tenantCmd.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
        tenantCmd.Parameters.AddWithValue("tid", tenantId.ToString());
        await tenantCmd.ExecuteNonQueryAsync();

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT resolution FROM platform.outbox_dead WHERE id = @id AND tenant_id = @tenantId;";
        cmd.Parameters.AddWithValue("id", deadId);
        cmd.Parameters.AddWithValue("tenantId", tenantId);
        var result = await cmd.ExecuteScalarAsync();
        await tx.CommitAsync();
        return result as string;
    }

    // ── T1: replay creates new outbox row + marks dead letter as replayed ─────

    [PostgresFact]
    public async Task ReplayAsync_ValidDeadLetter_CreatesOutboxRowAndResolvesDeadLetter()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var deadId = await InsertDeadLetterAsync(tenantId);
        var service = BuildService();

        var result = await service.ReplayAsync(tenantId, actorId, deadId, "Integration test replay");

        Assert.Equal(DeadLetterResolutionState.Resolved, result.State);
        Assert.NotEqual(Guid.Empty, result.EventId);
        Assert.True(result.At > DateTimeOffset.MinValue);

        // Dead letter must be resolved
        var resolution = await GetResolutionAsync(tenantId, deadId);
        Assert.Equal("replayed", resolution);

        // New outbox row must exist
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using var tenantCmd = conn.CreateCommand();
        tenantCmd.Transaction = tx;
        tenantCmd.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
        tenantCmd.Parameters.AddWithValue("tid", tenantId.ToString());
        await tenantCmd.ExecuteNonQueryAsync();

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT COUNT(*) FROM platform.outbox WHERE id = @id AND tenant_id = @tenantId;";
        cmd.Parameters.AddWithValue("id", result.EventId);
        cmd.Parameters.AddWithValue("tenantId", tenantId);
        var count = (long)(await cmd.ExecuteScalarAsync())!;
        await tx.CommitAsync();

        Assert.Equal(1, count);
    }

    // ── T2: second replay returns AlreadyResolved (409 guard) ────────────────

    [PostgresFact]
    public async Task ReplayAsync_AlreadyReplayed_ReturnsAlreadyResolved()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var deadId = await InsertDeadLetterAsync(tenantId);
        var service = BuildService();

        await service.ReplayAsync(tenantId, actorId, deadId, "First replay");
        var second = await service.ReplayAsync(tenantId, actorId, deadId, "Second replay attempt");

        Assert.Equal(DeadLetterResolutionState.AlreadyResolved, second.State);
    }

    // ── T3: discard resolves dead letter with a note (BR-PLT-63) ─────────────

    [PostgresFact]
    public async Task DiscardAsync_ValidDeadLetter_ResolvesWithNote()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var deadId = await InsertDeadLetterAsync(tenantId);
        var service = BuildService();

        var result = await service.DiscardAsync(tenantId, actorId, deadId, "Stale event, safe to discard");

        Assert.Equal(DeadLetterResolutionState.Resolved, result.State);
        var resolution = await GetResolutionAsync(tenantId, deadId);
        Assert.Equal("discarded", resolution);
    }

    // ── T4: replay on unknown ID returns NotFound ─────────────────────────────

    [PostgresFact]
    public async Task ReplayAsync_UnknownId_ReturnsNotFound()
    {
        if (!fixture.Enabled) return;

        var service = BuildService();
        var result = await service.ReplayAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "test");

        Assert.Equal(DeadLetterResolutionState.NotFound, result.State);
    }

    // ── T5: empty reason is rejected by service (BR-PLT-63) ──────────────────

    [Fact]
    public async Task ReplayAsync_EmptyReason_ThrowsArgumentException()
    {
        // This test does NOT need a live database — it's a service-layer guard.
        var service = BuildService();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ReplayAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ""));
    }

    // ── T6: list dead letters with resolution filter ──────────────────────────

    [PostgresFact]
    public async Task ListAsync_FilterByResolutionOpen_ReturnsOnlyOpenRows()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var service = BuildService();

        var open1 = await InsertDeadLetterAsync(tenantId);
        var open2 = await InsertDeadLetterAsync(tenantId);
        var toReplay = await InsertDeadLetterAsync(tenantId);
        await service.ReplayAsync(tenantId, actorId, toReplay, "Replayed in list test");

        var rows = await service.ListAsync(tenantId, null, "open", null, null, 50);

        var ids = rows.Select(r => r.Id).ToHashSet();
        Assert.Contains(open1, ids);
        Assert.Contains(open2, ids);
        Assert.DoesNotContain(toReplay, ids);
    }

    // ── T7: batch replay is atomic and idempotent (skips already resolved) ──

    [PostgresFact]
    public async Task ReplayBatchAsync_ReplaysOpenOnly_AndSkipsAlreadyResolved()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var service = BuildService();

        var open1 = await InsertDeadLetterAsync(tenantId);
        var open2 = await InsertDeadLetterAsync(tenantId);
        var alreadyResolved = await InsertDeadLetterAsync(tenantId);
        await service.DiscardAsync(tenantId, actorId, alreadyResolved, "Already discarded");

        var first = await service.ReplayBatchAsync(
            tenantId, actorId, [open1, open2, alreadyResolved], "Batch recovery");

        Assert.Equal(2, first.ReplayedCount);
        Assert.Equal(2, first.ReplayedEventIds.Count);
        Assert.Single(first.SkippedIds);
        Assert.Contains(alreadyResolved, first.SkippedIds);

        // Second call with the same IDs must replay 0 and skip all (strict idempotency).
        var second = await service.ReplayBatchAsync(
            tenantId, actorId, [open1, open2], "Duplicate batch click");
        Assert.Equal(0, second.ReplayedCount);
        Assert.Equal(2, second.SkippedIds.Count);
    }

    // ── T8: BR-PLT-66 1-year retention purge removes only old resolved rows ─

    [PostgresFact]
    public async Task PurgeResolvedAsync_DeletesOnlyResolvedRowsOlderThanCutoff()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var service = BuildService();

        var oldResolved = await InsertDeadLetterAsync(tenantId);
        var recentResolved = await InsertDeadLetterAsync(tenantId);
        var oldOpen = await InsertDeadLetterAsync(tenantId);

        await service.DiscardAsync(tenantId, actorId, oldResolved, "Old resolved");
        await service.DiscardAsync(tenantId, actorId, recentResolved, "Recent resolved");

        // Backdate resolved_at on oldResolved past 365 days.
        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE platform.outbox_dead SET resolved_at = now() - interval '366 days' WHERE id = @id;";
            cmd.Parameters.AddWithValue("id", oldResolved);
            await cmd.ExecuteNonQueryAsync();
        }

        var purged = await service.PurgeResolvedAsync(tenantId, DateTimeOffset.UtcNow.AddDays(-365), 100);
        Assert.Equal(1, purged);
        Assert.Null(await service.GetAsync(tenantId, oldResolved));
        Assert.NotNull(await service.GetAsync(tenantId, recentResolved));
        Assert.NotNull(await service.GetAsync(tenantId, oldOpen));
    }
}
