using System.Text.Json;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Construction.Platform.Domain.Tests.Identity;

public sealed class SensitiveGrantNotificationHandlerTests
{
    private sealed record CapturedCall(
        Guid ObservedTenantId,
        Guid ScopedSenderInstanceId,
        NotificationIntent Intent);

    private sealed class ScopedSpyState
    {
        public List<CapturedCall> Calls { get; } = [];
        public int CreatedScopes { get; set; }
        public int DisposedScopes { get; set; }
    }

    private sealed class ScopedRecordingNotificationSender(
        ITenantContext tenantContext,
        ScopedSpyState state) : INotificationSender, IDisposable
    {
        private readonly Guid _instanceId = Guid.NewGuid();
        private bool _disposed;

        public ScopedRecordingNotificationSender(
            ITenantContext tenantContext,
            ScopedSpyState state,
            bool _) : this(tenantContext, state)
        {
        }

        public Task<NotificationResult> EnqueueAsync(
            NotificationIntent intent,
            CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            Assert.True(tenantContext.HasTenant, "Expected ambient ITenantContext to be populated inside handler scope.");

            state.Calls.Add(new CapturedCall(
                tenantContext.Current.Value,
                _instanceId,
                intent));

            return Task.FromResult(new NotificationResult(
                NotificationOutcome.Created,
                1,
                0,
                0,
                []));
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                state.DisposedScopes++;
            }
        }
    }

    private static ServiceProvider BuildWorkerLikeServiceProvider(ScopedSpyState spyState)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Port=5432;Database=unused_in_unit_test;Username=app;Password=pw",
                ["Modules:Platform"] = "true",
                ["Platform:Jobs:Store"] = "InMemory",
                ["Identity:JwtSigningKey"] = "unit-test-production-safe-signing-key-32bytes!!"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging();

        // Match Construction.Worker/Program.cs ambient tenant registration
        services.AddSingleton<AsyncLocalTenantContext>();
        services.AddSingleton<ITenantContext>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        services.AddSingleton<ITenantSetter>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());

        services.AddPlatformInfrastructure(config);
        services.AddPlatformWorkerJobs(config, allowInMemoryStores: true);

        services.AddSingleton(spyState);
        services.RemoveAll<INotificationSender>();
        services.AddScoped<INotificationSender>(sp =>
        {
            var st = sp.GetRequiredService<ScopedSpyState>();
            st.CreatedScopes++;
            return new ScopedRecordingNotificationSender(
                sp.GetRequiredService<ITenantContext>(),
                st);
        });

        // Strict scope + build validation proves root-provider CompositeOutboxConsumerRegistry never resolves
        // scoped services directly from the root container.
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }

    [Fact]
    public async Task WorkerRegistry_ExplicitlyRegistersEvent_ResolvesScopedSenderInAsyncScope_PropagatesTenant_AndUsesPayloadIntentId()
    {
        var spy = new ScopedSpyState();
        await using var sp = BuildWorkerLikeServiceProvider(spy);

        var registry = sp.GetRequiredService<IOutboxConsumerRegistry>();
        var tenantSetter = sp.GetRequiredService<ITenantSetter>();
        var outboxRepo = new InMemoryOutboxRepository();

        var tenantId = Guid.CreateVersion7();
        var originalIntentId = Guid.CreateVersion7();
        var replayedOutboxRowId = Guid.CreateVersion7(); // Deliberately distinct from originalIntentId (simulates DeadLetterService.ReplayAsync)
        var roleId = Guid.CreateVersion7();
        var adminAr = Guid.CreateVersion7();
        var adminEn = Guid.CreateVersion7();

        var payload = new SensitivePermissionGrantedEvent(
            IntentId: originalIntentId,
            RoleId: roleId,
            RoleCode: "custom.deputy_admin",
            RoleNameAr: "نائب المدير",
            RoleNameEn: "Deputy Admin",
            PermissionCodes: ["platform.user.manage", "platform.audit.view"],
            Recipients:
            [
                new SensitiveGrantRecipientSnapshot(adminAr, "ar"),
                new SensitiveGrantRecipientSnapshot(adminEn, "en")
            ]);

        outboxRepo.Add(new OutboxMessage
        {
            Id = replayedOutboxRowId,
            TenantId = tenantId,
            AggregateType = "rbac",
            AggregateId = originalIntentId,
            AggregateVersion = 1,
            Type = SensitivePermissionGrantedEvent.EventTypeName,
            Payload = JsonSerializer.Serialize(payload, JsonSerializerOptions.Web),
            OccurredAt = DateTimeOffset.UtcNow.AddSeconds(-5),
            NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(-1),
            CorrelationId = originalIntentId
        });

        var dispatcher = new OutboxDispatcher(
            outboxRepo,
            tenantSetter,
            registry.DeliverAsync,
            workerId: "unit-worker");

        var processed = await dispatcher.ProcessBatchAsync();
        Assert.Equal(1, processed);

        // Proves event type was registered in CompositeOutboxConsumerRegistry (not silently skipped)
        var call = Assert.Single(spy.Calls);
        Assert.Equal(1, spy.CreatedScopes);
        Assert.Equal(1, spy.DisposedScopes); // Scope was created and disposed cleanly inside HandleAsync

        // Proves tenant context propagated from OutboxDispatcher into handler's async scope
        Assert.Equal(tenantId, call.ObservedTenantId);

        // Proves payload's stable IntentId is used (NOT the replayed OutboxMessage.Id)
        Assert.Equal(originalIntentId, call.Intent.IntentId);
        Assert.NotEqual(replayedOutboxRowId, call.Intent.IntentId);

        Assert.Equal("PLT.SECURITY.SENSITIVE_GRANT", call.Intent.TemplateCode);
        Assert.Equal("role", call.Intent.EntityType);
        Assert.Equal(roleId, call.Intent.EntityId);
        Assert.Equal("high", call.Intent.Priority);
        Assert.Equal($"/system/roles?roleId={roleId}", call.Intent.Link);
        Assert.Null(call.Intent.DedupeKey);

        Assert.Equal(2, call.Intent.Recipients.Count);
        Assert.Contains(call.Intent.Recipients, r => r.UserId == adminAr && r.Locale == "ar" && r.Email is null);
        Assert.Contains(call.Intent.Recipients, r => r.UserId == adminEn && r.Locale == "en" && r.Email is null);

        // D3: Role-oriented parameters only (permission + roleName; no userName, no reason)
        Assert.Equal(2, call.Intent.Parameters.Count);
        Assert.Equal("platform.audit.view, platform.user.manage", call.Intent.Parameters["permission"]);
        Assert.Equal("نائب المدير / Deputy Admin", call.Intent.Parameters["roleName"]);
        Assert.False(call.Intent.Parameters.ContainsKey("userName"));
        Assert.False(call.Intent.Parameters.ContainsKey("reason"));
    }

    [Fact]
    public async Task Handler_EmptyRecipients_ReturnsSafelyWithoutCreatingScopeOrCallingEnqueue()
    {
        var spy = new ScopedSpyState();
        await using var sp = BuildWorkerLikeServiceProvider(spy);

        var handler = sp.GetRequiredService<IEventHandler<SensitivePermissionGrantedEvent>>();
        var envelope = EventEnvelope<SensitivePermissionGrantedEvent>.Create(
            new SensitivePermissionGrantedEvent(
                IntentId: Guid.CreateVersion7(),
                RoleId: Guid.CreateVersion7(),
                RoleCode: "custom.empty",
                RoleNameAr: "فارغ",
                RoleNameEn: "Empty",
                PermissionCodes: ["platform.audit.view"],
                Recipients: []),
            tenantId: Guid.CreateVersion7());

        await handler.HandleAsync(envelope);

        Assert.Empty(spy.Calls);
        Assert.Equal(0, spy.CreatedScopes);
    }

    [Theory]
    [InlineData("ar", "مدقق أمني")]
    [InlineData("en", "Security Auditor")]
    public async Task Handler_SingleLocaleRecipients_UsesMatchingLocalizedRoleName(string locale, string expectedRoleName)
    {
        var spy = new ScopedSpyState();
        await using var sp = BuildWorkerLikeServiceProvider(spy);

        var handler = sp.GetRequiredService<IEventHandler<SensitivePermissionGrantedEvent>>();
        var intentId = Guid.CreateVersion7();
        var envelope = new EventEnvelope<SensitivePermissionGrantedEvent>(
            EventId: intentId,
            Type: SensitivePermissionGrantedEvent.EventTypeName,
            OccurredAt: DateTimeOffset.UtcNow,
            TenantId: Guid.CreateVersion7(),
            ProjectId: null,
            ActorId: Guid.CreateVersion7(),
            CorrelationId: intentId,
            CausationId: null,
            Payload: new SensitivePermissionGrantedEvent(
                IntentId: intentId,
                RoleId: Guid.CreateVersion7(),
                RoleCode: "custom.sec_auditor",
                RoleNameAr: "مدقق أمني",
                RoleNameEn: "Security Auditor",
                PermissionCodes: ["platform.audit.view"],
                Recipients: [new SensitiveGrantRecipientSnapshot(Guid.CreateVersion7(), locale)]));

        await handler.HandleAsync(envelope);

        var call = Assert.Single(spy.Calls);
        Assert.Equal(expectedRoleName, call.Intent.Parameters["roleName"]);
    }
}
