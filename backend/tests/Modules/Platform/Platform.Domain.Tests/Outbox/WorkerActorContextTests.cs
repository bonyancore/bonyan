using System.Data.Common;
using Construction.Kernel;
using Construction.Kernel.Audit;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Construction.Platform.Domain.Tests.Outbox;

public sealed class WorkerActorContextTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task OutboxDispatcher_PropagatesValidActorId_IntoAmbientUserContext_AndRestoresAfterDelivery()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var userContext = new AsyncLocalUserContext();
        var clock = new FixedClock(FixedNow);
        var repo = new InMemoryOutboxRepository();

        var tenantId = Ids.New();
        var actorId = Ids.New();
        repo.Add(CreateMessage(tenantId, "core.project.created.v1", actorId));

        Guid? observedUserId = null;
        bool observedAuthenticated = false;

        var dispatcher = new OutboxDispatcher(
            repo,
            tenantContext,
            (_, _) =>
            {
                observedAuthenticated = userContext.IsAuthenticated;
                observedUserId = userContext.UserId;
                return Task.CompletedTask;
            },
            workerId: "worker-test",
            clock: clock,
            userContextSetter: userContext);

        var processed = await dispatcher.ProcessBatchAsync();

        Assert.Equal(1, processed);
        Assert.True(observedAuthenticated);
        Assert.Equal(actorId, observedUserId);
        // Restored after batch
        Assert.False(userContext.IsAuthenticated);
        Assert.Null(userContext.UserId);
    }

    [Fact]
    public async Task OutboxDispatcher_SystemEvent_NullActorId_RunsUnauthenticated_EvenIfOuterActorSet()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var userContext = new AsyncLocalUserContext();
        var clock = new FixedClock(FixedNow);
        var repo = new InMemoryOutboxRepository();

        var tenantId = Ids.New();
        var outerActor = Ids.New();
        repo.Add(CreateMessage(tenantId, "platform.heartbeat.v1", actorId: null));

        bool observedAuthenticated = true;
        Guid? observedUserId = Guid.NewGuid();

        var dispatcher = new OutboxDispatcher(
            repo,
            tenantContext,
            (_, _) =>
            {
                observedAuthenticated = userContext.IsAuthenticated;
                observedUserId = userContext.UserId;
                return Task.CompletedTask;
            },
            workerId: "worker-test",
            clock: clock,
            userContextSetter: userContext);

        using (userContext.BeginScope(outerActor))
        {
            await dispatcher.ProcessBatchAsync();
            // Outer actor restored
            Assert.Equal(outerActor, userContext.UserId);
        }

        Assert.False(observedAuthenticated);
        Assert.Null(observedUserId);
    }

    [Theory]
    [InlineData(PlanChangedEvent.EventTypeName)]
    [InlineData(EntitlementChangedEvent.EventTypeName)]
    public async Task OutboxDispatcher_OperatorOnlyEvent_RunsInSystemScope_WhilePreservingMessageActorId(string eventType)
    {
        var tenantContext = new AsyncLocalTenantContext();
        var userContext = new AsyncLocalUserContext();
        var clock = new FixedClock(FixedNow);
        var repo = new InMemoryOutboxRepository();

        var tenantId = Ids.New();
        var operatorId = Ids.New();
        repo.Add(CreateMessage(tenantId, eventType, actorId: operatorId));

        bool observedAuthenticated = true;
        Guid? observedUserId = Guid.NewGuid();
        Guid? observedEnvelopeActorId = null;

        var dispatcher = new OutboxDispatcher(
            repo,
            tenantContext,
            (msg, _) =>
            {
                observedAuthenticated = userContext.IsAuthenticated;
                observedUserId = userContext.UserId;
                observedEnvelopeActorId = msg.ActorId;
                return Task.CompletedTask;
            },
            workerId: "worker-test",
            clock: clock,
            userContextSetter: userContext);

        await dispatcher.ProcessBatchAsync();

        // Ambient tenant IUserContext is system (never attributes operatorId as tenant user)
        Assert.False(observedAuthenticated);
        Assert.Null(observedUserId);
        // Raw message/envelope ActorId remains intact for direct consumer inspection
        Assert.Equal(operatorId, observedEnvelopeActorId);
    }

    [Fact]
    public async Task OutboxDispatcher_GuidEmptyActorId_FailsDeliveryWithoutLeakingScope_AndNextMessageSucceeds()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var userContext = new AsyncLocalUserContext();
        var clock = new FixedClock(FixedNow);
        var repo = new InMemoryOutboxRepository();

        var tenantId = Ids.New();
        var validActor = Ids.New();
        var corruptMsg = CreateMessage(tenantId, "core.project.created.v1", actorId: Guid.Empty);
        var validMsg = CreateMessage(tenantId, "core.project.created.v1", actorId: validActor);
        repo.Add(corruptMsg);
        repo.Add(validMsg);

        var delivered = new List<(Guid MessageId, Guid? AmbientUserId)>();

        var dispatcher = new OutboxDispatcher(
            repo,
            tenantContext,
            (msg, _) =>
            {
                delivered.Add((msg.Id, userContext.UserId));
                return Task.CompletedTask;
            },
            workerId: "worker-test",
            clock: clock,
            userContextSetter: userContext);

        await dispatcher.ProcessBatchAsync();

        // Corrupt message was rejected before delivery and marked failed (attempts incremented)
        Assert.Single(delivered);
        Assert.Equal(validMsg.Id, delivered[0].MessageId);
        Assert.Equal(validActor, delivered[0].AmbientUserId);
        Assert.Equal(1, corruptMsg.Attempts);
        Assert.Null(corruptMsg.DispatchedAt);
        Assert.NotNull(validMsg.DispatchedAt);
        Assert.False(userContext.IsAuthenticated);
        Assert.Null(userContext.UserId);
    }

    [Fact]
    public async Task OutboxDispatcher_FailedDelivery_RestoresContext_AndRetryPreservesOriginalActorId()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var userContext = new AsyncLocalUserContext();
        var clock = new FixedClock(FixedNow);
        var repo = new InMemoryOutboxRepository();

        var tenantId = Ids.New();
        var actorId = Ids.New();
        var msg = CreateMessage(tenantId, "core.project.created.v1", actorId);
        repo.Add(msg);

        var attemptCount = 0;
        var observedActors = new List<Guid?>();

        var dispatcher = new OutboxDispatcher(
            repo,
            tenantContext,
            (_, _) =>
            {
                attemptCount++;
                observedActors.Add(userContext.UserId);
                if (attemptCount == 1)
                {
                    throw new InvalidOperationException("transient failure");
                }

                return Task.CompletedTask;
            },
            workerId: "worker-test",
            clock: clock,
            userContextSetter: userContext);

        // Attempt 1 fails
        await dispatcher.ProcessBatchAsync();
        Assert.Equal(1, msg.Attempts);
        Assert.Null(msg.DispatchedAt);
        Assert.False(userContext.IsAuthenticated);
        Assert.Null(userContext.UserId);

        // Advance message NextAttemptAt to now so Attempt 2 claims it
        msg.NextAttemptAt = FixedNow.AddSeconds(-1);
        await dispatcher.ProcessBatchAsync();

        Assert.NotNull(msg.DispatchedAt);
        Assert.Equal([actorId, actorId], observedActors);
        Assert.False(userContext.IsAuthenticated);
    }

    [Fact]
    public async Task JobRunner_ClearsOuterHumanActor_ViaBeginSystemScope_AndRestoresAfterJob()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var userContext = new AsyncLocalUserContext();
        var clock = new FixedClock(FixedNow);
        var runner = new JobRunner(
            new InMemoryJobRunStore(),
            new InMemoryJobLock(),
            tenantContext,
            new AlwaysEnabledJobEnablement(),
            clock,
            userContext);

        var outerActor = Ids.New();
        bool? observedAuthenticated = null;
        Guid? observedUserId = Guid.NewGuid();

        var job = new DelegateJob((_, _) =>
        {
            observedAuthenticated = userContext.IsAuthenticated;
            observedUserId = userContext.UserId;
            return Task.CompletedTask;
        });

        using (userContext.BeginScope(outerActor))
        {
            await runner.RunAsync(job, TenantId.New());
            Assert.True(userContext.IsAuthenticated);
            Assert.Equal(outerActor, userContext.UserId);
        }

        Assert.False(observedAuthenticated);
        Assert.Null(observedUserId);
    }

    [Fact]
    public async Task AuditInterceptors_StampUserActor_AndSystemScopeClearsUpdatedByWhilePreservingCreatedBy()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var userContext = new AsyncLocalUserContext();
        var clock = new FixedClock(FixedNow);
        var auditWriter = new CapturingAuditTrailWriter();
        var tenantId = TenantId.New();
        var humanActor = Ids.New();

        var options = new DbContextOptionsBuilder<AuditTestDbContext>()
            .UseInMemoryDatabase($"plt114_audit_{Guid.NewGuid():N}")
            .AddInterceptors(
                new AuditSaveChangesInterceptor(tenantContext, userContext, clock),
                new AuditLogSaveChangesInterceptor(auditWriter, tenantContext, userContext))
            .Options;

        await using var db = new AuditTestDbContext(options);
        using var tenantScope = tenantContext.BeginScope(tenantId);

        var entity = new TestAuditedEntity { Id = Ids.New(), Name = "Initial" };

        // 1. Create under authenticated human actor
        using (userContext.BeginScope(humanActor))
        {
            db.Entities.Add(entity);
            await db.SaveChangesAsync();
        }

        Assert.Equal(humanActor, entity.CreatedBy);
        Assert.Equal(humanActor, entity.UpdatedBy);
        Assert.Equal(FixedNow.UtcDateTime, entity.CreatedAt);
        Assert.Equal(FixedNow.UtcDateTime, entity.UpdatedAt);

        // 2. Modify under system scope (UserId == null): UpdatedAt advances, UpdatedBy clears to null, CreatedBy preserved
        var later = FixedNow.AddHours(1);
        clock.UtcNow = later;
        using (userContext.BeginSystemScope())
        {
            entity.Name = "UpdatedBySystem";
            await db.SaveChangesAsync();
        }

        Assert.Equal(humanActor, entity.CreatedBy);
        Assert.Null(entity.UpdatedBy);
        Assert.Equal(FixedNow.UtcDateTime, entity.CreatedAt);
        Assert.Equal(later.UtcDateTime, entity.UpdatedAt);
    }

    private static OutboxMessage CreateMessage(Guid tenantId, string type, Guid? actorId) => new()
    {
        Id = Ids.New(),
        TenantId = tenantId,
        AggregateType = "test",
        AggregateId = Ids.New(),
        AggregateVersion = 1,
        Type = type,
        Payload = "{}",
        OccurredAt = FixedNow.AddMinutes(-1),
        NextAttemptAt = FixedNow.AddMinutes(-1),
        CorrelationId = Ids.New(),
        ActorId = actorId
    };

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;
    }

    private sealed class AlwaysEnabledJobEnablement : ITenantJobEnablement
    {
        public bool IsEnabled(Guid tenantId, string jobName) => true;
    }

    private sealed class DelegateJob(Func<JobContext, CancellationToken, Task> action) : IJob
    {
        public string JobName => "plt114_test_job";
        public string ModuleCode => "platform";
        public string Queue => JobQueues.Default;
        public string? Cron => null;
        public TimeSpan Timeout => TimeSpan.FromSeconds(10);
        public Task RunAsync(JobContext context, CancellationToken cancellationToken) => action(context, cancellationToken);
    }

    private sealed class CapturingAuditTrailWriter : IAuditTrailWriter
    {
        public List<AuditTrailRecord> Records { get; } = [];

        public Task WriteAsync(DbConnection connection, DbTransaction transaction, AuditTrailRecord record, CancellationToken cancellationToken = default)
        {
            Records.Add(record);
            return Task.CompletedTask;
        }
    }

    private sealed class TestAuditedEntity : IAuditableEntity, ITenantScopedEntity, IAuditLoggedEntity
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public TenantId TenantId { get; set; }
        public DateTime CreatedAt { get; set; }
        public Guid? CreatedBy { get; set; }
        public DateTime UpdatedAt { get; set; }
        public Guid? UpdatedBy { get; set; }

        public string AuditModuleCode => "platform";
        public string AuditEntityType => "test_entity";
        public Guid? AuditEntityId => Id;
        public Guid? AuditProjectId => null;
    }

    private sealed class AuditTestDbContext(DbContextOptions<AuditTestDbContext> options) : DbContext(options)
    {
        public DbSet<TestAuditedEntity> Entities => Set<TestAuditedEntity>();
    }
}

