using System.Data.Common;
using Construction.Kernel.Tenancy;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.Outbox;

/// <summary>
/// PLT-215 / PLT-234 on real PostgreSQL: verifies that unregistered event types and malformed JSON
/// payloads for registered event types bypass retry backoff and move straight to
/// <c>platform.outbox_dead</c> on attempt 1.
/// </summary>
public sealed class UnknownEventDeadLetterPostgresTests(PlatformPostgresFixture fixture)
    : IClassFixture<PlatformPostgresFixture>
{
    private static readonly Guid Tenant = Guid.Parse("22222222-2222-7222-8222-222222222222");

    private sealed record KnownEvent(Guid Id, string Name);

    [PostgresFact]
    public async Task UnknownEventType_GoesStraightToOutboxDeadOnAttemptOne()
    {
        var messageId = Guid.CreateVersion7();
        await InsertOutboxAsync(messageId, "plt.unregistered.event.v1", """{"secret":"do-not-leak"}""");

        var services = new ServiceCollection().BuildServiceProvider();
        var registry = new CompositeOutboxConsumerRegistry(services);
        var dispatcher = CreateDispatcher(registry);

        var processed = await dispatcher.ProcessBatchAsync(batchSize: 10);

        Assert.Equal(1, processed);

        var outboxRow = await ReadOutboxRowAsync(messageId);
        Assert.Equal(1, outboxRow.Attempts);
        Assert.Null(outboxRow.DispatchedAt);
        Assert.NotNull(outboxRow.DeadAt);

        var deadRow = await ReadDeadRowAsync(messageId);
        Assert.Equal(1, deadRow.Attempts);
        Assert.Equal("unregistered", deadRow.Category);
        Assert.Equal(nameof(UnknownOutboxEventTypeException), deadRow.ErrorClass);
        Assert.DoesNotContain("do-not-leak", deadRow.LastError, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task MalformedJsonForRegisteredEvent_GoesStraightToOutboxDeadOnAttemptOne()
    {
        var messageId = Guid.CreateVersion7();
        // platform.outbox.payload is jsonb; use valid JSON whose shape fails KnownEvent deserialization (JsonException).
        await InsertOutboxAsync(messageId, "plt.registered.event.v1", """{"id":"not-a-guid","name":"bad"}""");

        var services = new ServiceCollection().BuildServiceProvider();
        var registry = new CompositeOutboxConsumerRegistry(services);
        registry.RegisterEventType("plt.registered.event.v1", typeof(KnownEvent));
        var dispatcher = CreateDispatcher(registry);

        var processed = await dispatcher.ProcessBatchAsync(batchSize: 10);

        Assert.Equal(1, processed);

        var outboxRow = await ReadOutboxRowAsync(messageId);
        Assert.Equal(1, outboxRow.Attempts);
        Assert.Null(outboxRow.DispatchedAt);
        Assert.NotNull(outboxRow.DeadAt);

        var deadRow = await ReadDeadRowAsync(messageId);
        Assert.Equal(1, deadRow.Attempts);
        Assert.Equal("serialization", deadRow.Category);
        Assert.Equal(nameof(System.Text.Json.JsonException), deadRow.ErrorClass);
    }

    private OutboxDispatcher CreateDispatcher(CompositeOutboxConsumerRegistry registry)
    {
        var repo = new PostgresOutboxRepository(async cancellationToken =>
        {
            var connection = new NpgsqlConnection(fixture.AdminConnectionString);
            await connection.OpenAsync(cancellationToken);
            return (DbConnection)connection;
        });

        return new OutboxDispatcher(
            repo,
            new AsyncLocalTenantContext(),
            registry.DeliverAsync,
            workerId: "plt215-worker");
    }

    private async Task InsertOutboxAsync(Guid id, string eventType, string payload)
    {
        await using var connection = await fixture.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO platform.outbox
                (id, tenant_id, aggregate_type, aggregate_id, aggregate_version, type, payload,
                 occurred_at, attempts, next_attempt_at, correlation_id)
            VALUES (@id, @tenant, 'platform.test', @aggregate, 1, @type, @payload::jsonb,
                    now(), 0, now(), @correlation);
            """;
        command.Parameters.Add(new NpgsqlParameter("id", id));
        command.Parameters.Add(new NpgsqlParameter("tenant", Tenant));
        command.Parameters.Add(new NpgsqlParameter("aggregate", Guid.CreateVersion7()));
        command.Parameters.Add(new NpgsqlParameter("type", eventType));
        command.Parameters.Add(new NpgsqlParameter("payload", payload));
        command.Parameters.Add(new NpgsqlParameter("correlation", Guid.CreateVersion7()));
        await command.ExecuteNonQueryAsync();
    }

    private async Task<(int Attempts, DateTimeOffset? DispatchedAt, DateTimeOffset? DeadAt)> ReadOutboxRowAsync(Guid id)
    {
        await using var connection = await fixture.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT attempts, dispatched_at, dead_at FROM platform.outbox WHERE id = @id;";
        command.Parameters.Add(new NpgsqlParameter("id", id));

        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (
            reader.GetInt32(0),
            reader.IsDBNull(1) ? null : reader.GetFieldValue<DateTimeOffset>(1),
            reader.IsDBNull(2) ? null : reader.GetFieldValue<DateTimeOffset>(2));
    }

    private async Task<(int Attempts, string Category, string ErrorClass, string LastError)> ReadDeadRowAsync(Guid originalEventId)
    {
        await using var connection = await fixture.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT attempts, last_error_category, error_class, last_error
            FROM platform.outbox_dead
            WHERE original_event_id = @id;
            """;
        command.Parameters.Add(new NpgsqlParameter("id", originalEventId));

        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (
            reader.GetInt32(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3));
    }
}
