using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Platform.Domain.Tests.Outbox;

public sealed class CompositeOutboxConsumerRegistryTests
{
    [EventType("test.sample.happened.v1")]
    private sealed record SampleHappened(Guid SampleId, string Name);

    private static OutboxMessage CreateMessage(string eventType, string payload) => new()
    {
        Id = Guid.CreateVersion7(),
        TenantId = Guid.CreateVersion7(),
        AggregateType = "sample",
        AggregateId = Guid.CreateVersion7(),
        AggregateVersion = 1,
        Type = eventType,
        Payload = payload,
        OccurredAt = DateTimeOffset.UtcNow,
        NextAttemptAt = DateTimeOffset.UtcNow
    };

    [Fact]
    public async Task DeliverAsync_UnregisteredEventType_ThrowsUnknownOutboxEventTypeException()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var registry = new CompositeOutboxConsumerRegistry(services);
        var message = CreateMessage("docs.document_revision.approved.v1", "{}");

        var ex = await Assert.ThrowsAsync<UnknownOutboxEventTypeException>(
            () => registry.DeliverAsync(message));

        Assert.Equal(message.Type, ex.EventType);
        Assert.Equal(message.Id, ex.MessageId);
    }

    [Fact]
    public async Task DeliverAsync_NullDeserializedPayload_ThrowsUnknownOutboxEventTypeException()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var registry = new CompositeOutboxConsumerRegistry(services);
        registry.RegisterEventType("test.sample.happened.v1", typeof(SampleHappened));
        var message = CreateMessage("test.sample.happened.v1", "null");

        var ex = await Assert.ThrowsAsync<UnknownOutboxEventTypeException>(
            () => registry.DeliverAsync(message));

        Assert.Equal(message.Type, ex.EventType);
        Assert.Equal(message.Id, ex.MessageId);
    }

    [Fact]
    public async Task DeliverAsync_RegisteredEventTypeWithNoHandlers_CompletesWithoutThrowing()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var registry = new CompositeOutboxConsumerRegistry(services);
        registry.RegisterEventType("test.sample.happened.v1", typeof(SampleHappened));
        var message = CreateMessage(
            "test.sample.happened.v1",
            """{"sampleId":"00000000-0000-0000-0000-000000000001","name":"ok"}""");

        var exception = await Record.ExceptionAsync(() => registry.DeliverAsync(message));

        Assert.Null(exception);
    }
}
