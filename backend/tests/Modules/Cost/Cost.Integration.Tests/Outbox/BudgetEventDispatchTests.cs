using System.Collections.Concurrent;
using System.Data.Common;
using Construction.Cost.Contracts.Events;
using Construction.Cost.Integration.Tests;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Construction.Cost.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Cost.Integration.Tests.Outbox;

/// <summary>
/// T-206e-I08…I10: the fan-out half of CST-206. The other suite proves the row is written in the
/// approval's transaction and reads it back with raw SQL; these tests take the real
/// <see cref="OutboxDispatcher"/>, the real <see cref="PostgresOutboxRepository"/> over
/// <c>platform.outbox</c> and the real <see cref="CompositeOutboxConsumerRegistry"/>, register a
/// subscriber through the same <see cref="IEventHandler{TEvent}"/> contract a downstream module will
/// use (CST-203 is the first real one), and assert what that subscriber actually receives: the typed
/// payload, the tenant scope the dispatcher put it in, the retry after a failing handler, and two
/// tenants that must not see each other's events.
/// </summary>
public sealed class BudgetEventDispatchTests(CostPostgresFixture fixture) : IClassFixture<CostPostgresFixture>
{
    [DockerFact]
    public async Task I08_RealDispatcher_DeliversBothEventTypesToARegisteredSubscriber()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var first = await scope.SubmitAsync();
        await scope.ApproveAsync(first);

        // A new request arrives after the approval committed, so it gets its own scope.
        await using var revisionScope = await BudgetEventScope.OpenAsync(fixture, scope.Tenant);
        var second = await revisionScope.CreateAndSubmitVersionAsync(first.Id);
        await revisionScope.ApproveAsync(second);

        var approved = new RecordingSubscriber<BudgetApprovedV1>(payload => payload.BudgetId);
        var revised = new RecordingSubscriber<BudgetRevisedV1>(payload => payload.BudgetId);
        var (dispatcher, tenantSetter) = BuildDispatcher(new MutableClock(DateTimeOffset.UtcNow), approved, revised);

        var processed = await dispatcher.ProcessBatchAsync(batchSize: 200);
        Assert.True(processed > 0, "the dispatcher claimed nothing, so the fan-out was not exercised.");

        var approvedDelivery = Assert.Single(approved.ForBudget(first.Id));
        Assert.Equal(BudgetApprovedV1.EventTypeName, approvedDelivery.Type);
        Assert.Equal(first.Id, approvedDelivery.Payload.BudgetId);
        Assert.Equal(first.ProjectId, approvedDelivery.Payload.ProjectId);
        Assert.Equal(1, approvedDelivery.Payload.Version);
        Assert.Equal(first.TotalAmount, (decimal?)approvedDelivery.Payload.TotalAmount);
        Assert.Equal(first.Currency, approvedDelivery.Payload.Currency);
        Assert.NotEmpty(approvedDelivery.Payload.Lines);
        Assert.Equal(scope.Tenant.Value, approvedDelivery.TenantId);
        Assert.Equal(scope.Tenant.Value, approvedDelivery.TenantSeenByHandler);

        // A revision is a new budget row, so the revised event is keyed by the new version's id.
        var revisedDelivery = Assert.Single(revised.ForBudget(second.Id));
        Assert.Equal(BudgetRevisedV1.EventTypeName, revisedDelivery.Type);
        Assert.Equal(2, revisedDelivery.Payload.Version);
        Assert.Equal(1, revisedDelivery.Payload.PreviousVersion);
        Assert.Equal(BudgetRevisedV1.RevisionKind, revisedDelivery.Payload.Kind);
        Assert.Equal("scope change", revisedDelivery.Payload.ChangeReason);
        Assert.Equal(scope.Tenant.Value, revisedDelivery.TenantSeenByHandler);
        Assert.NotEqual(approvedDelivery.EventId, revisedDelivery.EventId);

        // Same rows the approvals wrote, now dispatched — the dispatcher did not append anything.
        var approvedRows = await scope.ReadOutboxAsync(first.Id);
        var approvedRow = Assert.Single(approvedRows);
        Assert.Equal(approvedDelivery.EventId, approvedRow.Id);
        Assert.NotNull(approvedRow.DispatchedAt);

        var revisedRows = await revisionScope.ReadOutboxAsync(second.Id);
        var revisedRow = Assert.Single(revisedRows);
        Assert.Equal(revisedDelivery.EventId, revisedRow.Id);
        Assert.NotNull(revisedRow.DispatchedAt);

        // The dispatcher's tenant scope is a scope, not a leak.
        Assert.False(tenantSetter.HasTenant);
        await Task.CompletedTask;
    }

    [DockerFact]
    public async Task I09_FailingSubscriber_IsRetriedAndDeliveredOnTheNextRound()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var submitted = await scope.SubmitAsync();
        await scope.ApproveAsync(submitted);

        var subscriber = new RecordingSubscriber<BudgetApprovedV1>(payload => payload.BudgetId)
        {
            FailOnceFor = submitted.Id
        };
        var clock = new MutableClock(DateTimeOffset.UtcNow);
        var (dispatcher, _) = BuildDispatcher(clock, subscriber);

        await dispatcher.ProcessBatchAsync(batchSize: 200);

        var afterFailure = Assert.Single(await scope.ReadOutboxAsync(submitted.Id));
        Assert.Equal(1, afterFailure.Attempts);
        Assert.Null(afterFailure.DispatchedAt);
        Assert.Null(afterFailure.DeadAt);
        Assert.Empty(subscriber.ForBudget(submitted.Id));
        Assert.Equal(1, subscriber.FailedAttempts);

        // The dispatcher schedules the first retry ten seconds out; the claim compares against the
        // database's clock, so bring the row's due time forward the way elapsed time would.
        clock.Advance(TimeSpan.FromSeconds(11));
        await MakeDueAsync(afterFailure.Id);
        await dispatcher.ProcessBatchAsync(batchSize: 200);

        var afterRetry = Assert.Single(await scope.ReadOutboxAsync(submitted.Id));
        Assert.Equal(1, afterRetry.Attempts);
        Assert.NotNull(afterRetry.DispatchedAt);
        Assert.Null(afterRetry.DeadAt);

        var delivery = Assert.Single(subscriber.ForBudget(submitted.Id));
        Assert.Equal(submitted.Id, delivery.Payload.BudgetId);
        Assert.Equal(scope.Tenant.Value, delivery.TenantSeenByHandler);
    }

    [DockerFact]
    public async Task I10_TwoTenants_EachEventIsDeliveredInsideItsOwnTenantScope()
    {
        await using var firstScope = await BudgetEventScope.OpenAsync(fixture);
        await using var secondScope = await BudgetEventScope.OpenAsync(fixture);

        var firstBudget = await firstScope.SubmitAsync();
        await firstScope.ApproveAsync(firstBudget);

        var secondBudget = await secondScope.SubmitAsync();
        await secondScope.ApproveAsync(secondBudget);

        var subscriber = new RecordingSubscriber<BudgetApprovedV1>(payload => payload.BudgetId);
        var (dispatcher, _) = BuildDispatcher(new MutableClock(DateTimeOffset.UtcNow), subscriber);
        await dispatcher.ProcessBatchAsync(batchSize: 200);

        var firstDelivery = Assert.Single(subscriber.ForBudget(firstBudget.Id));
        var secondDelivery = Assert.Single(subscriber.ForBudget(secondBudget.Id));

        Assert.Equal(firstScope.Tenant.Value, firstDelivery.TenantId);
        Assert.Equal(firstScope.Tenant.Value, firstDelivery.TenantSeenByHandler);
        Assert.Equal(secondScope.Tenant.Value, secondDelivery.TenantId);
        Assert.Equal(secondScope.Tenant.Value, secondDelivery.TenantSeenByHandler);
        Assert.NotEqual(firstDelivery.TenantSeenByHandler, secondDelivery.TenantSeenByHandler);

        // RLS still answers the "row belongs to" question the same way the dispatch scope did.
        Assert.Single(await firstScope.ReadOutboxAsync(firstBudget.Id));
        Assert.Empty(await firstScope.ReadOutboxAsync(secondBudget.Id));
        Assert.Single(await secondScope.ReadOutboxAsync(secondBudget.Id));
        Assert.Empty(await secondScope.ReadOutboxAsync(firstBudget.Id));
    }

    /// <summary>
    /// T-206e-I07 (the half the original suite left out): the 5,000-line payload must survive the
    /// dispatcher and reach a subscriber intact — the plan asks for the size test "against a real
    /// subscriber", not just a stored row.
    /// </summary>
    [DockerFact]
    public async Task I12_FiveThousandLinePayload_ReachesTheSubscriberIntact()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var submitted = await scope.SubmitWithLinesAsync(BudgetEventScope.LargeLineCount);
        await scope.ApproveAsync(submitted);

        var subscriber = new RecordingSubscriber<BudgetApprovedV1>(payload => payload.BudgetId);
        var (dispatcher, _) = BuildDispatcher(new MutableClock(DateTimeOffset.UtcNow), subscriber);
        await dispatcher.ProcessBatchAsync(batchSize: 200);

        var delivery = Assert.Single(subscriber.ForBudget(submitted.Id));
        Assert.Equal(BudgetEventScope.LargeLineCount, delivery.Payload.Lines.Count);
        Assert.Equal(
            delivery.Payload.Lines.Sum(line => line.TotalAmount),
            delivery.Payload.TotalAmount);
        Assert.All(delivery.Payload.Lines, line =>
        {
            Assert.NotEqual(Guid.Empty, line.WorkPackageId);
            Assert.NotEqual(Guid.Empty, line.CostCodeId);
        });
        Assert.NotNull(Assert.Single(await scope.ReadOutboxAsync(submitted.Id)).DispatchedAt);
    }

    /// <summary>
    /// T-206e-I11: the module's own registrations are what the Worker's shared dispatcher reads at
    /// startup. This resolves them from the production registration (not a hand-built map) so a missing
    /// <c>IOutboxEventTypeRegistration</c> cannot pass as "the events are published".
    /// </summary>
    [DockerFact]
    public void I11_CostModuleRegistration_DeclaresBothEventTypesForTheSharedDispatcher()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AdminConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddCostInfrastructure(configuration);

        using var provider = services.BuildServiceProvider();
        var registrations = provider.GetServices<IOutboxEventTypeRegistration>().ToArray();
        Assert.NotEmpty(registrations);

        var registrar = new RecordingRegistrar();
        foreach (var registration in registrations)
        {
            registration.RegisterEventTypes(registrar);
        }

        Assert.Equal(typeof(BudgetApprovedV1), registrar.Types[BudgetApprovedV1.EventTypeName]);
        Assert.Equal(typeof(BudgetRevisedV1), registrar.Types[BudgetRevisedV1.EventTypeName]);
    }

    private async Task MakeDueAsync(Guid messageId)
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "UPDATE platform.outbox SET next_attempt_at = now() - interval '1 second' WHERE id = @id;";
        command.Parameters.Add(new NpgsqlParameter("id", messageId));
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    private (OutboxDispatcher Dispatcher, SettableTenantContext TenantSetter) BuildDispatcher(
        MutableClock clock,
        params ProbeSubscriber[] subscribers)
    {
        var services = new ServiceCollection();
        var tenantSetter = new SettableTenantContext();

        foreach (var subscriber in subscribers)
        {
            subscriber.TenantContext = tenantSetter;
            services.AddSingleton(subscriber.GetType(), subscriber);

            foreach (var contract in subscriber.GetType().GetInterfaces()
                         .Where(candidate => candidate.IsGenericType &&
                                             candidate.GetGenericTypeDefinition() == typeof(IEventHandler<>)))
            {
                services.AddSingleton(contract, subscriber);
            }
        }

        var provider = services.BuildServiceProvider();
        var registry = new CompositeOutboxConsumerRegistry(provider);
        registry.RegisterEventType(BudgetApprovedV1.EventTypeName, typeof(BudgetApprovedV1));
        registry.RegisterEventType(BudgetRevisedV1.EventTypeName, typeof(BudgetRevisedV1));

        var repository = new PostgresOutboxRepository(
            _ => Task.FromResult<DbConnection>(new NpgsqlConnection(fixture.AdminConnectionString)));

        var dispatcher = new OutboxDispatcher(
            repository,
            tenantSetter,
            (message, cancellationToken) => registry.DeliverAsync(message, cancellationToken),
            "cst-206-dispatch-test",
            clock);

        return (dispatcher, tenantSetter);
    }

    /// <summary>What a downstream module's handler sees, recorded so the test can assert on it.</summary>
    private abstract class ProbeSubscriber
    {
        public ITenantContext? TenantContext { get; set; }
    }

    /// <summary>
    /// A downstream subscriber, written the way another module writes one: an
    /// <see cref="IEventHandler{TEvent}"/> over the published contract, reading the tenant from the
    /// ambient context the dispatcher sets. Nothing here is registered in production DI — CST-203 is the
    /// first real consumer — so the test registers it to prove the payload and the scope arrive intact.
    /// </summary>
    private sealed class RecordingSubscriber<TEvent>(Func<TEvent, Guid> aggregateId)
        : ProbeSubscriber, IEventHandler<TEvent>
        where TEvent : IIntegrationEvent
    {
        private readonly ConcurrentQueue<Delivery> _deliveries = new();
        private int _failedForTarget;

        public Guid? FailOnceFor { get; init; }

        public int FailedAttempts => _failedForTarget;

        public IReadOnlyList<Delivery> Deliveries => _deliveries.ToArray();

        public IEnumerable<Delivery> ForBudget(Guid budgetId) =>
            Deliveries.Where(delivery => aggregateId(delivery.Payload) == budgetId);

        public string ModuleCode => "cost.test-subscriber";

        public Task HandleAsync(
            EventEnvelope<TEvent> envelope,
            CancellationToken cancellationToken = default)
        {
            if (FailOnceFor is { } target &&
                aggregateId(envelope.Payload) == target &&
                Interlocked.CompareExchange(ref _failedForTarget, 1, 0) == 0)
            {
                throw new InvalidOperationException("subscriber unavailable (injected for I09)");
            }

            var tenantContext = TenantContext
                ?? throw new InvalidOperationException("the dispatcher did not run the handler in a tenant scope.");

            _deliveries.Enqueue(new Delivery(
                envelope.EventId,
                envelope.Type,
                envelope.TenantId,
                tenantContext.Current.Value,
                envelope.Payload));

            return Task.CompletedTask;
        }

        public sealed record Delivery(
            Guid EventId,
            string Type,
            Guid TenantId,
            Guid TenantSeenByHandler,
            TEvent Payload);
    }

    private sealed class RecordingRegistrar : IOutboxEventTypeRegistrar
    {
        public Dictionary<string, Type> Types { get; } = new(StringComparer.Ordinal);

        public void RegisterEventType(string eventType, Type payloadType) =>
            Types[eventType] = payloadType;
    }

    private sealed class MutableClock(DateTimeOffset utcNow) : IClock
    {
        private DateTimeOffset _now = utcNow;

        public DateTimeOffset UtcNow => _now;

        public void Advance(TimeSpan by) => _now = _now.Add(by);
    }
}
