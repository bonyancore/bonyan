using System.Diagnostics;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Infrastructure.Observability;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Construction.Platform.Infrastructure.Jobs.Outbox;

/// <summary>
/// Function delegate to dispatch a raw outbox message to its registered event consumer.
/// Receives the OutboxMessage and CancellationToken.
/// </summary>
public delegate Task OutboxMessageDeliveryHandler(OutboxMessage message, CancellationToken cancellationToken);

/// <summary>
/// Worker dispatcher loop implementing PLT-202 claim -> deliver -> mark lifecycle.
/// </summary>
public sealed class OutboxDispatcher
{
    /// <summary>
    /// Event types published exclusively by platform operators (<c>platform.operator_users</c>).
    /// Their <c>ActorId</c> belongs to the operator identity namespace, not tenant <c>platform.users</c>,
    /// so Worker delivery runs them in system scope to prevent misattributing an operator ID as a tenant
    /// user (<c>actor_type='user'</c>), while keeping <c>envelope.ActorId</c> intact for consumers.
    /// </summary>
    private static readonly HashSet<string> OperatorOnlyEventTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        PlanChangedEvent.EventTypeName,
        EntitlementChangedEvent.EventTypeName
    };

    private readonly IOutboxRepository _repository;
    private readonly ITenantSetter _tenantSetter;
    private readonly OutboxMessageDeliveryHandler _deliveryHandler;
    private readonly string _workerId;
    private readonly IClock _clock;
    private readonly IUserContextSetter? _userContextSetter;
    private readonly ILogger<OutboxDispatcher> _logger;

    public OutboxDispatcher(
        IOutboxRepository repository,
        ITenantSetter tenantSetter,
        OutboxMessageDeliveryHandler deliveryHandler,
        string? workerId = null,
        IClock? clock = null,
        IUserContextSetter? userContextSetter = null,
        ILogger<OutboxDispatcher>? logger = null)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _tenantSetter = tenantSetter ?? throw new ArgumentNullException(nameof(tenantSetter));
        _deliveryHandler = deliveryHandler ?? throw new ArgumentNullException(nameof(deliveryHandler));
        _workerId = workerId ?? $"worker-{Guid.NewGuid():N}";
        _clock = clock ?? new SystemClock();
        _userContextSetter = userContextSetter;
        _logger = logger ?? NullLogger<OutboxDispatcher>.Instance;
    }

    /// <summary>
    /// Executes one round of claiming and delivering outbox messages.
    /// Returns the number of messages processed in this round.
    /// </summary>
    public async Task<int> ProcessBatchAsync(
        int batchSize = 50,
        TimeSpan? leaseDuration = null,
        CancellationToken cancellationToken = default)
    {
        var lease = leaseDuration ?? TimeSpan.FromSeconds(60);

        // 1. Claim batch in short transaction with SKIP LOCKED
        var batch = await _repository.ClaimBatchAsync(batchSize, _workerId, lease, cancellationToken).ConfigureAwait(false);
        if (batch.Count == 0)
        {
            await RecordMetricsAsync(cancellationToken).ConfigureAwait(false);
            return 0;
        }

        // 2. Deliver each message outside the claim transaction
        foreach (var message in batch)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var correlationId = message.CorrelationId == Guid.Empty ? message.Id : message.CorrelationId;
            using var activity = PlatformTelemetry.ActivitySource.StartActivity("outbox.dispatch", ActivityKind.Consumer);
            activity?.SetTag(Correlation.CorrelationIdKey, correlationId.ToString("D"));
            activity?.SetTag(Correlation.TenantIdKey, message.TenantId.ToString("D"));
            activity?.SetTag("outbox.message_id", message.Id.ToString("D"));
            activity?.SetTag("outbox.event_type", message.Type);

            using var logScope = _logger.BeginScope(new Dictionary<string, object>
            {
                [Correlation.CorrelationIdKey] = correlationId.ToString("D"),
                [Correlation.TenantIdKey] = message.TenantId.ToString("D"),
                ["outbox.message_id"] = message.Id.ToString("D"),
                ["outbox.event_type"] = message.Type
            });

            try
            {
                // S2: Set ambient tenant context from the envelope/message tenantId
                using var tenantScope = _tenantSetter.BeginScope(new TenantId(message.TenantId));

                // PLT-114 / D5: Set ambient actor context from the trusted envelope ActorId.
                // Operator-only events run in system scope so operator IDs are never attributed as tenant users.
                // Invalid Guid.Empty actors throw inside BeginScope and route through retry/dead-letter handling.
                using var actorScope = _userContextSetter is null
                    ? null
                    : OperatorOnlyEventTypes.Contains(message.Type)
                        ? _userContextSetter.BeginSystemScope()
                        : _userContextSetter.BeginScope(message.ActorId);

                // Deliver to consumer(s)
                await _deliveryHandler(message, cancellationToken).ConfigureAwait(false);

                // Success: mark dispatched
                await _repository.MarkDispatchedAsync(message.Id, _clock.UtcNow, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Unregistered event types and malformed JSON are non-transient: dead-letter immediately
                // instead of burning 5 retry attempts.
                var nextAttempt = message.Attempts + 1;
                var immediateDeadLetter = exception is UnknownOutboxEventTypeException or System.Text.Json.JsonException;
                var (nextDelay, isDead) = immediateDeadLetter
                    ? (TimeSpan.Zero, true)
                    : CalculateBackoff(nextAttempt);
                var failedAt = _clock.UtcNow;
                var nextAttemptAt = failedAt.Add(nextDelay);
                var (category, errorClass, summary) = DeadLettering.Summarise(exception);

                activity?.SetStatus(ActivityStatusCode.Error, errorClass);

                _logger.LogWarning(
                    "Outbox message delivery failed. EventType={EventType} MessageId={MessageId} Attempt={Attempt} Dead={IsDead} ErrorClass={ErrorClass}",
                    message.Type,
                    message.Id,
                    nextAttempt,
                    isDead,
                    errorClass);

                await _repository.MarkFailedAsync(
                    message,
                    nextAttempt,
                    failedAt,
                    nextAttemptAt,
                    isDead,
                    errorClass,
                    summary,
                    category,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        await RecordMetricsAsync(cancellationToken).ConfigureAwait(false);
        return batch.Count;
    }

    /// <summary>
    /// Backoff schedule per Brief §2.5 / Recipe PLT-202 / PLT-204:
    /// Attempt 1 -> +10s
    /// Attempt 2 -> +1m
    /// Attempt 3 -> +5m
    /// Attempt 4 -> +30m
    /// Attempt 5 -> +2h
    /// After 5th failure -> dead letter
    /// </summary>
    public static (TimeSpan Delay, bool IsDead) CalculateBackoff(int attempt)
    {
        return attempt switch
        {
            1 => (TimeSpan.FromSeconds(10), false),
            2 => (TimeSpan.FromMinutes(1), false),
            3 => (TimeSpan.FromMinutes(5), false),
            4 => (TimeSpan.FromMinutes(30), false),
            5 => (TimeSpan.FromHours(2), true),
            _ => (TimeSpan.FromHours(2), true)
        };
    }

    private async Task RecordMetricsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var metrics = await _repository.GetMetricsAsync(cancellationToken).ConfigureAwait(false);
            PlatformTelemetry.RecordOutboxMetrics(metrics);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                var errorClass = exception.GetType().Name;
                _logger.LogDebug(
                    "Outbox metrics refresh failed. ErrorClass={ErrorClass}",
                    errorClass);
            }
        }
    }
}
