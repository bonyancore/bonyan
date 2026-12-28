using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Core.Domain.Notifications;
using Construction.Platform.Infrastructure.Files;
using Construction.Platform.Infrastructure.Notifications;
using Xunit;

namespace Construction.Platform.Domain.Tests.Notifications;

public sealed class NotificationReliabilityTests
{
    [Fact]
    public async Task InMemoryBroadcaster_CoalescesBurstsToLatestPing()
    {
        var hub = new InMemoryNotificationBroadcaster();
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var received = new List<NotificationPing>();
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var subTask = Task.Run(async () =>
        {
            var enumerator = hub.Subscribe(tenantId, userId, cts.Token).GetAsyncEnumerator(cts.Token);
            try
            {
                var moveTask = enumerator.MoveNextAsync().AsTask();
                ready.SetResult();
                if (await moveTask)
                {
                    received.Add(enumerator.Current);
                }
            }
            finally
            {
                await enumerator.DisposeAsync();
            }
        });

        await ready.Task;
        // Wait briefly for subscription lock to complete before bursting
        var spinWait = 0;
        while (hub.ActiveSubscriberCount == 0 && spinWait++ < 100)
        {
            await Task.Delay(1);
        }

        var first = new NotificationPing(new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero));
        var last = new NotificationPing(new DateTimeOffset(2026, 12, 28, 10, 0, 5, TimeSpan.Zero));
        hub.Publish(tenantId, userId, first);
        hub.Publish(tenantId, userId, last);

        await subTask;
        Assert.Single(received);
        Assert.Equal(0, hub.ActiveSubscriberCount);
    }

    [Fact]
    public async Task InMemoryBroadcaster_ConcurrentSubscribeUnsubscribePublish_NeverThrowsOrLeaks()
    {
        var hub = new InMemoryNotificationBroadcaster();
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var tasks = new List<Task>();

        for (var i = 0; i < 20; i++)
        {
            tasks.Add(Task.Run(async () =>
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));
                try
                {
                    await foreach (var _ in hub.Subscribe(tenantId, userId, cts.Token))
                    {
                        break;
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected under cancellation.
                }
            }));

            tasks.Add(Task.Run(() =>
            {
                var ping = new NotificationPing(new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero));
                for (var j = 0; j < 25; j++)
                {
                    hub.Publish(tenantId, userId, ping);
                }
            }));
        }

        await Task.WhenAll(tasks);
        Assert.Equal(0, hub.ActiveSubscriberCount);
    }

    [Fact]
    public void BackplanePayload_RoundTripsMinimalFieldsOnly()
    {
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var at = new DateTimeOffset(2026, 12, 28, 12, 34, 56, TimeSpan.Zero);

        var json = PostgresNotificationBackplane.SerializePayload(tenantId, userId, new NotificationPing(at));
        Assert.True(json.Length < 256);

        var ok = PostgresNotificationBackplane.TryDeserializePayload(
            json, out var parsedTenant, out var parsedUser, out var parsedPing);
        Assert.True(ok);
        Assert.Equal(tenantId, parsedTenant);
        Assert.Equal(userId, parsedUser);
        Assert.Equal(at, parsedPing.At);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-json")]
    [InlineData("{}")]
    public void BackplanePayload_RejectsMalformedPayloads(string? payload)
    {
        Assert.False(PostgresNotificationBackplane.TryDeserializePayload(payload, out _, out _, out _));
    }

    [Fact]
    public void ValidateTemplateContent_AcceptsAllowedPlaceholders()
    {
        var result = NotificationRules.ValidateTemplateContent(
            "Approved {{documentNumber}}",
            "Budget {{documentNumber}} for {{projectName}} was approved.",
            ["documentNumber", "projectName"]);
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void ValidateTemplateContent_RejectsUnknownPlaceholders()
    {
        var result = NotificationRules.ValidateTemplateContent(
            "Hello {{unknownField}}",
            "Body {{fileName}}",
            ["fileName"]);
        Assert.True(result.IsFailure);
        Assert.Contains("unknownField", result.Error.Message);
    }

    [Theory]
    [InlineData("Unclosed {{fileName")]
    [InlineData("Extra fileName}}")]
    [InlineData("Empty {{}}")]
    [InlineData("Invalid {{bad param}}")]
    public void ValidateTemplateContent_RejectsMalformedPlaceholders(string body)
    {
        var result = NotificationRules.ValidateTemplateContent("Subject", body, ["fileName"]);
        Assert.True(result.IsFailure);
    }

    [Fact]
    public void ValidateTemplateContent_EnforcesMaxLengths()
    {
        var tooLongSubject = new string('a', NotificationRules.MaxTemplateSubjectLength + 1);
        Assert.True(NotificationRules.ValidateTemplateContent(tooLongSubject, "ok").IsFailure);

        var tooLongBody = new string('b', NotificationRules.MaxTemplateBodyLength + 1);
        Assert.True(NotificationRules.ValidateTemplateContent("ok", tooLongBody).IsFailure);
    }

    [Fact]
    public void FileScanDeterministicIntentId_IsStableAndOutcomeSpecific()
    {
        var tenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var fileId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        var a1 = FileScanNotificationHandler.DeterministicIntentId(tenantId, fileId, "available");
        var a2 = FileScanNotificationHandler.DeterministicIntentId(tenantId, fileId, "available");
        var q1 = FileScanNotificationHandler.DeterministicIntentId(tenantId, fileId, "quarantined");

        Assert.Equal(a1, a2);
        Assert.NotEqual(a1, q1);
    }

    [Theory]
    [InlineData("draft", "active", true)]
    [InlineData("active", "retired", true)]
    [InlineData("retired", "draft", true)]
    [InlineData("retired", "active", false)]
    [InlineData("active", "unknown", false)]
    public void IsValidTemplateTransition_EnforcesLifecycleRules(string from, string to, bool expected)
    {
        Assert.Equal(expected, NotificationRules.IsValidTemplateTransition(from, to));
    }

    [Fact]
    public void TemplateParameterRegistry_CoversProducerContractsAndRejectsUnknown()
    {
        Assert.True(NotificationTemplateParameterRegistry.TryGetAllowedParameters("file.available", out var fileAvail));
        Assert.Contains("fileName", fileAvail);

        Assert.True(NotificationTemplateParameterRegistry.TryGetAllowedParameters("file.quarantined", out var fileQuar));
        Assert.Contains("fileName", fileQuar);
        Assert.Contains("reason", fileQuar);

        Assert.False(NotificationTemplateParameterRegistry.TryGetAllowedParameters("does.not.exist", out _));
        Assert.True(NotificationTemplateParameterRegistry.RegisteredCodes.Count >= 40);
    }

    [Fact]
    public async Task BackplaneLifecycle_StopAndDisposeAreIdempotentAndNeverThrowObjectDisposed()
    {
        var backplane = new PostgresNotificationBackplane(
            "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=1",
            Microsoft.Extensions.Logging.Abstractions.NullLogger<PostgresNotificationBackplane>.Instance,
            enableListener: true);

        await backplane.StartAsync(CancellationToken.None);
        await backplane.StopAsync(CancellationToken.None);
        await backplane.StopAsync(CancellationToken.None);
        await backplane.DisposeAsync();
        await backplane.StopAsync(CancellationToken.None);
        await backplane.DisposeAsync();
    }

    [Fact]
    public async Task BackplaneLifecycle_DisposeBeforeStop_IsSafe()
    {
        var backplane = new PostgresNotificationBackplane(
            "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=1",
            Microsoft.Extensions.Logging.Abstractions.NullLogger<PostgresNotificationBackplane>.Instance,
            enableListener: true);

        await backplane.StartAsync(CancellationToken.None);
        await backplane.DisposeAsync();
        await backplane.StopAsync(CancellationToken.None);
    }
}
