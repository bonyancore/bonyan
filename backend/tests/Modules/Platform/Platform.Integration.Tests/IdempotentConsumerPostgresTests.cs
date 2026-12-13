using Construction.Messaging;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests;

/// <summary>
/// PLT-201: Proves duplicate suppression and concurrent deduplication for
/// <see cref="DbProcessedEventStore"/> against a real PostgreSQL database.
/// BR-PLT-11: an event must not be processed more than once per consumer.
/// BR-PLT-12: concurrent duplicates must be handled safely (FOR UPDATE / ON CONFLICT DO NOTHING).
/// </summary>
[Collection("PlatformPostgres")]
public sealed class IdempotentConsumerPostgresTests(PlatformPostgresFixture fixture)
{
    // ── helpers ──────────────────────────────────────────────────────────────

    private DbProcessedEventStore BuildStore() =>
        new(async ct =>
        {
            var conn = new NpgsqlConnection(fixture.AdminConnectionString);
            await conn.OpenAsync(ct);
            return conn;
        });

    // ── T1: duplicate event is skipped ───────────────────────────────────────

    [PostgresFact]
    public async Task TryRecord_SameConsumerAndEventId_SecondCallReturnsFalse()
    {
        if (!fixture.Enabled) return;

        var store = BuildStore();
        var consumer = "test.consumer." + Guid.NewGuid().ToString("N");
        var eventId = Guid.NewGuid();

        // First call: should record and return true
        await using var ctx1 = await store.BeginTransactionAsync();
        var first = await ctx1.TryRecordProcessedAsync(consumer, eventId);
        await ctx1.CommitAsync();

        // Second call: same consumer + event_id → ON CONFLICT DO NOTHING → returns false
        await using var ctx2 = await store.BeginTransactionAsync();
        var second = await ctx2.TryRecordProcessedAsync(consumer, eventId);
        await ctx2.CommitAsync();

        Assert.True(first, "First call should record the event.");
        Assert.False(second, "Second call with the same event_id must be skipped.");
    }

    // ── T2: different consumer, same event_id → both succeed ─────────────────

    [PostgresFact]
    public async Task TryRecord_DifferentConsumers_SameEventId_BothSucceed()
    {
        if (!fixture.Enabled) return;

        var store = BuildStore();
        var eventId = Guid.NewGuid();
        var consumerA = "consumer.A." + Guid.NewGuid().ToString("N");
        var consumerB = "consumer.B." + Guid.NewGuid().ToString("N");

        await using var ctxA = await store.BeginTransactionAsync();
        var resultA = await ctxA.TryRecordProcessedAsync(consumerA, eventId);
        await ctxA.CommitAsync();

        await using var ctxB = await store.BeginTransactionAsync();
        var resultB = await ctxB.TryRecordProcessedAsync(consumerB, eventId);
        await ctxB.CommitAsync();

        Assert.True(resultA, "Consumer A should process its first event.");
        Assert.True(resultB, "Consumer B should process the same event_id independently.");
    }

    // ── T3: 100 concurrent tasks, 30% duplicate IDs → exactly 70 DB rows ─────

    [PostgresFact]
    public async Task TryRecord_ConcurrentDuplicates_OnlyUniqueEventsStored()
    {
        if (!fixture.Enabled) return;

        var store = BuildStore();
        var consumer = "concurrent.consumer." + Guid.NewGuid().ToString("N");

        // 100 event IDs where every 3rd one is a duplicate of the first 30
        // → 70 unique IDs, 30 duplicates
        var unique = Enumerable.Range(0, 70).Select(_ => Guid.NewGuid()).ToArray();
        var duplicates = unique[..30];
        var allIds = unique.Concat(duplicates).OrderBy(_ => Guid.NewGuid()).ToArray(); // shuffle

        var tasks = allIds.Select(async eventId =>
        {
            await using var ctx = await store.BeginTransactionAsync();
            var recorded = await ctx.TryRecordProcessedAsync(consumer, eventId);
            await ctx.CommitAsync();
            return recorded;
        });

        var results = await Task.WhenAll(tasks);

        // Count rows for this consumer directly
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM platform.processed_events WHERE consumer = @c;";
        cmd.Parameters.AddWithValue("c", consumer);
        var count = (long)(await cmd.ExecuteScalarAsync())!;

        Assert.Equal(70, count);
        Assert.Equal(70, results.Count(r => r)); // exactly 70 TryRecord returned true
    }

    // ── T4: rollback does not persist the event ───────────────────────────────

    [PostgresFact]
    public async Task TryRecord_RolledBack_DoesNotPersistEvent()
    {
        if (!fixture.Enabled) return;

        var store = BuildStore();
        var consumer = "rollback.consumer." + Guid.NewGuid().ToString("N");
        var eventId = Guid.NewGuid();

        // Record but rollback
        await using var ctx1 = await store.BeginTransactionAsync();
        await ctx1.TryRecordProcessedAsync(consumer, eventId);
        await ctx1.RollbackAsync();

        // After rollback the same event_id must be recordable again
        await using var ctx2 = await store.BeginTransactionAsync();
        var second = await ctx2.TryRecordProcessedAsync(consumer, eventId);
        await ctx2.CommitAsync();

        Assert.True(second, "Event rolled back must be re-processable.");
    }
}
