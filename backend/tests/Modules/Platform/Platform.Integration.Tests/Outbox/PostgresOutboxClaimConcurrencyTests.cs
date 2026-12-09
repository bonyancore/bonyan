using System.Data.Common;
using Construction.Persistence;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.Outbox;

/// <summary>
/// PLT-205 on real PostgreSQL: the claim recipe is <c>SELECT ... FOR UPDATE SKIP LOCKED</c> inside a
/// short transaction, and the only honest proof of it is several workers claiming at the same moment
/// against the migrated table. In-memory fakes cannot reproduce row locks, so nothing here uses them.
/// </summary>
public sealed class PostgresOutboxClaimConcurrencyTests(PlatformPostgresFixture fixture)
    : IClassFixture<PlatformPostgresFixture>
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-7111-8111-111111111111");

    [PostgresFact]
    public async Task C01_ConcurrentWorkers_NeverClaimTheSameEvent()
    {
        const int events = 40;
        const int workers = 4;
        const int batchSize = 10;

        var ids = await SeedAsync(events, distinctAggregates: true);

        var claims = await Task.WhenAll(Enumerable.Range(0, workers).Select(worker =>
            Task.Run(() => ClaimAsync($"worker-{worker}", batchSize))));

        var all = claims.SelectMany(c => c).ToList();

        Assert.Equal(events, all.Count);
        Assert.Equal(events, all.Select(m => m.Id).Distinct().Count());
        Assert.True(all.Select(m => m.Id).Order().SequenceEqual(ids.Order()));
        Assert.All(all, message => Assert.StartsWith("worker-", message.LockedBy));
    }

    [PostgresFact]
    public async Task C02_AClaimedBatch_CarriesItsWorkerAndALease()
    {
        await SeedAsync(1, distinctAggregates: true);

        var before = DateTimeOffset.UtcNow;
        var claimed = await ClaimAsync("worker-a", 5, TimeSpan.FromSeconds(45));

        var message = Assert.Single(claimed);
        Assert.Equal("worker-a", message.LockedBy);
        Assert.NotNull(message.LockedUntil);
        Assert.True(message.LockedUntil >= before.AddSeconds(40));

        var stored = await ReadLockAsync(message.Id);
        Assert.Equal("worker-a", stored.LockedBy);
        Assert.NotNull(stored.LockedUntil);
    }

    [PostgresFact]
    public async Task C03_A_LiveLease_HidesTheEvent_UntilItExpires()
    {
        var ids = await SeedAsync(1, distinctAggregates: true);

        var first = await ClaimAsync("worker-a", 5, TimeSpan.FromMinutes(5));
        Assert.Single(first);

        var second = await ClaimAsync("worker-b", 5, TimeSpan.FromMinutes(5));
        Assert.Empty(second);

        await ExpireLeaseAsync(ids[0]);

        var third = await ClaimAsync("worker-b", 5, TimeSpan.FromMinutes(5));
        var reclaimed = Assert.Single(third);
        Assert.Equal(ids[0], reclaimed.Id);
        Assert.Equal("worker-b", reclaimed.LockedBy);
    }

    [PostgresFact]
    public async Task C04_OneAggregate_ReleasesOnlyItsOldestPendingEvent()
    {
        var aggregate = Guid.CreateVersion7();
        var versions = await SeedAggregateAsync(aggregate, versions: 3);

        var first = await ClaimAsync("worker-a", 10);

        var only = Assert.Single(first);
        Assert.Equal(versions[0], only.Id);
        Assert.Equal(aggregate, only.AggregateId);

        var repository = Repository();
        await repository.MarkDispatchedAsync(versions[0], DateTimeOffset.UtcNow);

        var second = await ClaimAsync("worker-a", 10);
        var next = Assert.Single(second);
        Assert.Equal(versions[1], next.Id);
    }

    [PostgresFact]
    public async Task C05_ADeadOrDispatchedEvent_IsNeverClaimed()
    {
        var ids = await SeedAsync(2, distinctAggregates: true);

        await ExecuteAsync(
            "UPDATE platform.outbox SET dispatched_at = now() WHERE id = @id;",
            ("id", ids[0]));
        await ExecuteAsync(
            "UPDATE platform.outbox SET dead_at = now() WHERE id = @id;",
            ("id", ids[1]));

        Assert.Empty(await ClaimAsync("worker-a", 10));
    }

    private PostgresOutboxRepository Repository()
    {
        return new PostgresOutboxRepository(async cancellationToken =>
        {
            var connection = new NpgsqlConnection(fixture.AdminConnectionString);
            await connection.OpenAsync(cancellationToken);
            return (DbConnection)connection;
        });
    }

    private async Task<IReadOnlyList<OutboxMessage>> ClaimAsync(
        string worker,
        int batchSize,
        TimeSpan? lease = null)
    {
        return await Repository().ClaimBatchAsync(
            batchSize,
            worker,
            lease ?? TimeSpan.FromSeconds(30));
    }

    private async Task<List<Guid>> SeedAsync(int count, bool distinctAggregates)
    {
        var ids = new List<Guid>(count);
        var aggregate = Guid.CreateVersion7();

        for (var i = 0; i < count; i++)
        {
            var id = Guid.CreateVersion7();
            ids.Add(id);
            await InsertAsync(
                id,
                distinctAggregates ? Guid.CreateVersion7() : aggregate,
                version: i + 1);
        }

        return ids;
    }

    private async Task<List<Guid>> SeedAggregateAsync(Guid aggregate, int versions)
    {
        var ids = new List<Guid>(versions);

        for (var version = 1; version <= versions; version++)
        {
            var id = Guid.CreateVersion7();
            ids.Add(id);
            await InsertAsync(id, aggregate, version);
        }

        return ids;
    }

    private Task InsertAsync(Guid id, Guid aggregateId, long version)
    {
        return ExecuteAsync(
            """
            INSERT INTO platform.outbox
                (id, tenant_id, aggregate_type, aggregate_id, aggregate_version, type, payload,
                 occurred_at, attempts, next_attempt_at, correlation_id)
            VALUES (@id, @tenant, 'cost.budget', @aggregate, @version, 'cost.test.event.v1', '{}'::jsonb,
                    now(), 0, now(), @correlation);
            """,
            ("id", id),
            ("tenant", Tenant),
            ("aggregate", aggregateId),
            ("version", version),
            ("correlation", Guid.CreateVersion7()));
    }

    private async Task<(string? LockedBy, DateTimeOffset? LockedUntil)> ReadLockAsync(Guid id)
    {
        await using var connection = await fixture.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT locked_by, locked_until FROM platform.outbox WHERE id = @id;";
        command.Parameters.Add(new NpgsqlParameter("id", id));

        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (
            reader.IsDBNull(0) ? null : reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetFieldValue<DateTimeOffset>(1));
    }

    private Task ExpireLeaseAsync(Guid id) =>
        ExecuteAsync(
            "UPDATE platform.outbox SET locked_until = now() - interval '1 second' WHERE id = @id;",
            ("id", id));

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await fixture.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        foreach (var (name, value) in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter(name, value));
        }

        await command.ExecuteNonQueryAsync();
    }
}
