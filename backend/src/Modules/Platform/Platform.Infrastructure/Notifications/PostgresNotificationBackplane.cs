using System.Text.Json;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Construction.Platform.Infrastructure.Notifications;

/// <summary>
/// Cross-process notification refresh backplane backed by PostgreSQL LISTEN/NOTIFY.
/// <para>
/// Worker and API run in separate host processes. When a notification transaction commits,
/// <see cref="PublishAsync"/> emits a tiny payload (tenant ID, user ID, timestamp — no message
/// body or sensitive data) on the shared <see cref="ChannelName"/> channel via <c>pg_notify</c>.
/// Each API instance holds a dedicated LISTEN connection managed by this hosted service and
/// fans incoming pings out to its local SSE subscribers via <see cref="InMemoryNotificationBroadcaster"/>.
/// </para>
/// </summary>
public sealed class PostgresNotificationBackplane : INotificationBroadcaster, IHostedService, IAsyncDisposable
{
    public const string ChannelName = "bonyan_notifications";

    private static readonly TimeSpan MinReconnectDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan MaxReconnectDelay = TimeSpan.FromSeconds(15);

    private readonly string _connectionString;
    private readonly InMemoryNotificationBroadcaster _localHub = new();
    private readonly ILogger<PostgresNotificationBackplane> _logger;
    private readonly CancellationTokenSource _shutdownCts = new();
    private readonly Lock _lifecycleGate = new();
    private readonly TaskCompletionSource _listeningReady =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TimeProvider _clock;
    private readonly bool _enableListener;
    private Task? _listenerTask;
    private bool _stopped;
    private bool _disposed;

    public PostgresNotificationBackplane(
        IConfiguration configuration,
        ILogger<PostgresNotificationBackplane> logger,
        TimeProvider? clock = null)
        : this(
            configuration?.GetConnectionString("Default")
                ?? throw new InvalidOperationException("Connection string 'Default' is not configured."),
            logger,
            clock,
            enableListener: true)
    {
    }

    public PostgresNotificationBackplane(
        string connectionString,
        ILogger<PostgresNotificationBackplane> logger,
        TimeProvider? clock = null,
        bool enableListener = true)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'Default' is not configured.");
        }

        _connectionString = connectionString;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _clock = clock ?? TimeProvider.System;
        _enableListener = enableListener;
    }

    public int ActiveSubscriberCount => _localHub.ActiveSubscriberCount;

    /// <summary>
    /// Completes once the dedicated PostgreSQL LISTEN connection has registered on
    /// <see cref="ChannelName"/>. Used by tests for deterministic readiness without arbitrary delays.
    /// </summary>
    public Task WaitUntilListeningAsync(CancellationToken cancellationToken = default) =>
        _listeningReady.Task.WaitAsync(cancellationToken);

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_enableListener)
        {
            _listeningReady.TrySetResult();
            return Task.CompletedTask;
        }

        lock (_lifecycleGate)
        {
            if (_stopped || _disposed || _listenerTask is not null)
            {
                return Task.CompletedTask;
            }

            var token = _shutdownCts.Token;
            _listenerTask = Task.Run(() => ListenLoopAsync(token), CancellationToken.None);
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        Task? listener;
        var shouldCancel = false;
        lock (_lifecycleGate)
        {
            if (_disposed)
            {
                return;
            }

            if (!_stopped)
            {
                _stopped = true;
                shouldCancel = true;
            }

            listener = _listenerTask;
        }

        if (shouldCancel)
        {
            await _shutdownCts.CancelAsync().ConfigureAwait(false);
        }

        _listeningReady.TrySetCanceled(CancellationToken.None);

        if (listener is not null)
        {
            try
            {
                await listener.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown or caller timeout.
            }
        }
    }

    public IAsyncEnumerable<NotificationPing> Subscribe(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken) =>
        _localHub.Subscribe(tenantId, userId, cancellationToken);

    /// <summary>
    /// Best-effort synchronous publish used by legacy callers. Prefer <see cref="PublishAsync"/>.
    /// Always delivers to local subscribers and schedules the cross-process <c>pg_notify</c>.
    /// </summary>
    public void Publish(Guid tenantId, Guid userId, NotificationPing ping)
    {
        _localHub.Publish(tenantId, userId, ping);

        CancellationToken token;
        lock (_lifecycleGate)
        {
            if (_stopped || _disposed)
            {
                return;
            }

            token = _shutdownCts.Token;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await NotifyPostgresAsync(tenantId, userId, ping, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(
                    ex,
                    "Failed to publish notification ping to PostgreSQL backplane for tenant {TenantId} user {UserId}.",
                    tenantId,
                    userId);
            }
        });
    }

    /// <summary>
    /// Publishes a lightweight refresh ping across processes via PostgreSQL <c>pg_notify</c>.
    /// Never throws to avoid rolling back or failing an already-committed notification; failures
    /// are logged with structured context and recovered by client polling/reconnect.
    /// </summary>
    public async Task PublishAsync(
        Guid tenantId,
        Guid userId,
        NotificationPing ping,
        CancellationToken cancellationToken = default)
    {
        _localHub.Publish(tenantId, userId, ping);
        try
        {
            await NotifyPostgresAsync(tenantId, userId, ping, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "Failed to publish notification ping to PostgreSQL backplane for tenant {TenantId} user {UserId}.",
                tenantId,
                userId);
        }
    }

    private async Task NotifyPostgresAsync(
        Guid tenantId,
        Guid userId,
        NotificationPing ping,
        CancellationToken cancellationToken)
    {
        var payload = SerializePayload(tenantId, userId, ping);
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT pg_notify(@channel, @payload);";
        command.Parameters.AddWithValue("channel", ChannelName);
        command.Parameters.AddWithValue("payload", payload);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task ListenLoopAsync(CancellationToken cancellationToken)
    {
        var delay = MinReconnectDelay;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                connection.Notification += OnPostgresNotification;
                try
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    await using (var listen = connection.CreateCommand())
                    {
                        listen.CommandText = "LISTEN bonyan_notifications;";
                        await listen.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }

                    delay = MinReconnectDelay;
                    _listeningReady.TrySetResult();
                    if (_logger.IsEnabled(LogLevel.Information))
                    {
                        _logger.LogInformation(
                            "Notification backplane listening on PostgreSQL channel {Channel}.",
                            ChannelName);
                    }

                    while (!cancellationToken.IsCancellationRequested)
                    {
                        await connection.WaitAsync(cancellationToken).ConfigureAwait(false);
                    }
                }
                finally
                {
                    connection.Notification -= OnPostgresNotification;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "PostgreSQL notification backplane listener disconnected; retrying in {DelayMs}ms.",
                    (int)delay.TotalMilliseconds);
                try
                {
                    await Task.Delay(delay, _clock, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                delay = TimeSpan.FromMilliseconds(
                    Math.Min(delay.TotalMilliseconds * 2, MaxReconnectDelay.TotalMilliseconds));
            }
        }
    }

    private void OnPostgresNotification(object sender, NpgsqlNotificationEventArgs args)
    {
        if (!string.Equals(args.Channel, ChannelName, StringComparison.Ordinal))
        {
            return;
        }

        if (!TryDeserializePayload(args.Payload, out var tenantId, out var userId, out var ping))
        {
            _logger.LogWarning(
                "Ignored malformed notification backplane payload on channel {Channel}.",
                args.Channel);
            return;
        }

        _localHub.Publish(tenantId, userId, ping);
    }

    public static string SerializePayload(Guid tenantId, Guid userId, NotificationPing ping) =>
        JsonSerializer.Serialize(new BackplanePayload(tenantId, userId, ping.At));

    public static bool TryDeserializePayload(
        string? payload,
        out Guid tenantId,
        out Guid userId,
        out NotificationPing ping)
    {
        tenantId = Guid.Empty;
        userId = Guid.Empty;
        ping = default!;
        if (string.IsNullOrWhiteSpace(payload))
        {
            return false;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<BackplanePayload>(payload);
            if (parsed is null || parsed.T == Guid.Empty || parsed.U == Guid.Empty)
            {
                return false;
            }

            tenantId = parsed.T;
            userId = parsed.U;
            ping = new NotificationPing(parsed.A);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task? listener;
        var shouldCancel = false;
        lock (_lifecycleGate)
        {
            if (_disposed)
            {
                return;
            }

            if (!_stopped)
            {
                _stopped = true;
                shouldCancel = true;
            }

            listener = _listenerTask;
        }

        if (shouldCancel)
        {
            await _shutdownCts.CancelAsync().ConfigureAwait(false);
        }

        _listeningReady.TrySetCanceled(CancellationToken.None);

        if (listener is not null)
        {
            try
            {
                await listener.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown.
            }
        }

        lock (_lifecycleGate)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
        }

        _shutdownCts.Dispose();
    }

    private sealed record BackplanePayload(Guid T, Guid U, DateTimeOffset A);
}
