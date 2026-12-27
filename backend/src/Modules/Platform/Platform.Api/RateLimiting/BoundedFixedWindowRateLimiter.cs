using System.Globalization;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Api.RateLimiting;

public enum RateLimitDecisionReason
{
    Allowed,
    WindowLimitExceeded,
    CapacityExhausted
}

public readonly record struct RateLimitDecision(
    bool Allowed,
    RateLimitDecisionReason Reason,
    TimeSpan RetryAfter);

/// <summary>
/// Bounded, concurrency-safe fixed-window partition manager for PLT-233.
/// It never evicts active partitions, uses lazy window reset, a bounded periodic cleanup,
/// and bounded capacity-pressure cleanup. Capacity exhaustion is tracked separately
/// from an ordinary window-limit rejection.
/// </summary>
public sealed class BoundedFixedWindowRateLimiter : IDisposable
{
    private const int DefaultCleanupIntervalSeconds = 60;
    private const int DefaultMaxCleanupPerSweep = 512;
    private const int DefaultMaxPressureCleanupScan = 1024;
    private static readonly TimeSpan CapacityExhaustionRetryAfter = TimeSpan.FromSeconds(60);

    private sealed class WindowEntry
    {
        public DateTimeOffset WindowEnd { get; set; }

        public int Count { get; set; }
    }

    private sealed record QueuedPartition(string Key, WindowEntry Entry);

    private readonly object _gate = new();
    private readonly Dictionary<string, WindowEntry> _entries = new(StringComparer.Ordinal);
    private readonly Queue<QueuedPartition> _queue = new();
    private readonly Dictionary<string, DateTimeOffset> _lastLogAt = new(StringComparer.Ordinal);
    private readonly string _endpoint;
    private readonly string _partitionType;
    private readonly string _rateLimitNamespace;
    private readonly int _permitLimit;
    private readonly TimeSpan _window;
    private readonly int _capacity;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger? _logger;
    private readonly TimeSpan _cleanupInterval;
    private readonly int _maxCleanupPerSweep;
    private readonly int _maxPressureCleanupScan;
    private readonly ITimer? _timer;

    public BoundedFixedWindowRateLimiter(
        string endpoint,
        string partitionType,
        string rateLimitNamespace,
        int permitLimit,
        TimeSpan window,
        int capacity,
        TimeProvider timeProvider,
        ILogger? logger = null,
        int cleanupIntervalSeconds = DefaultCleanupIntervalSeconds,
        int maxCleanupPerSweep = DefaultMaxCleanupPerSweep,
        int maxPressureCleanupScan = DefaultMaxPressureCleanupScan,
        bool enableTimer = true)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            throw new ArgumentException("Endpoint is required.", nameof(endpoint));
        }

        if (string.IsNullOrWhiteSpace(partitionType))
        {
            throw new ArgumentException("Partition type is required.", nameof(partitionType));
        }

        if (string.IsNullOrWhiteSpace(rateLimitNamespace))
        {
            throw new ArgumentException("Namespace is required.", nameof(rateLimitNamespace));
        }

        if (permitLimit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(permitLimit), "Permit limit must be at least 1.");
        }

        if (window <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(window), "Window must be positive.");
        }

        if (capacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be at least 1.");
        }

        if (cleanupIntervalSeconds < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(cleanupIntervalSeconds), "Cleanup interval must be at least 1 second.");
        }

        if (maxCleanupPerSweep < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCleanupPerSweep), "Cleanup sweep bound must be at least 1.");
        }

        if (maxPressureCleanupScan < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxPressureCleanupScan), "Pressure cleanup bound must be at least 1.");
        }

        _endpoint = endpoint;
        _partitionType = partitionType;
        _rateLimitNamespace = rateLimitNamespace;
        _permitLimit = permitLimit;
        _window = window;
        _capacity = capacity;
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger;
        _cleanupInterval = TimeSpan.FromSeconds(cleanupIntervalSeconds);
        _maxCleanupPerSweep = maxCleanupPerSweep;
        _maxPressureCleanupScan = maxPressureCleanupScan;

        if (enableTimer)
        {
            _timer = _timeProvider.CreateTimer(
                static state => ((BoundedFixedWindowRateLimiter)state!).RunPeriodicCleanup(),
                this,
                _cleanupInterval,
                _cleanupInterval);
        }
    }

    public int Capacity => _capacity;

    public int PartitionCount
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    public RateLimitDecision TryAcquire(string partitionKey)
    {
        if (string.IsNullOrWhiteSpace(partitionKey))
        {
            throw new ArgumentException("Partition key is required.", nameof(partitionKey));
        }

        lock (_gate)
        {
            var now = _timeProvider.GetUtcNow();
            if (_entries.TryGetValue(partitionKey, out var existing))
            {
                ResetIfExpired(existing, now);
                if (existing.Count < _permitLimit)
                {
                    existing.Count++;
                    return new RateLimitDecision(true, RateLimitDecisionReason.Allowed, existing.WindowEnd - now);
                }

                PlatformAuthRateLimitMetrics.RecordRejection(
                    _endpoint,
                    _partitionType,
                    _rateLimitNamespace,
                    "window_limit");

                LogThrottledLocked(
                    "window_limit",
                    now,
                    LogLevel.Warning,
                    "window_limit");

                return new RateLimitDecision(
                    false,
                    RateLimitDecisionReason.WindowLimitExceeded,
                    existing.WindowEnd - now);
            }

            if (_entries.Count >= _capacity)
            {
                RemoveExpiredLocked(now, _maxPressureCleanupScan);
                if (_entries.Count >= _capacity)
                {
                    PlatformAuthRateLimitMetrics.RecordCapacityEvent(
                        _endpoint,
                        _partitionType,
                        _rateLimitNamespace,
                        "100");

                    PlatformAuthRateLimitMetrics.RecordRejection(
                        _endpoint,
                        _partitionType,
                        _rateLimitNamespace,
                        "capacity_exhausted");

                    LogThrottledLocked(
                        "capacity_exhausted",
                        now,
                        LogLevel.Warning,
                        "capacity exhaustion (capacity_exhausted)");

                    return new RateLimitDecision(
                        false,
                        RateLimitDecisionReason.CapacityExhausted,
                        CapacityExhaustionRetryAfter);
                }
            }

            var entry = new WindowEntry
            {
                WindowEnd = now + _window,
                Count = 1
            };
            _entries.Add(partitionKey, entry);
            _queue.Enqueue(new QueuedPartition(partitionKey, entry));
            RecordCapacityThresholdsLocked(now);

            return new RateLimitDecision(true, RateLimitDecisionReason.Allowed, entry.WindowEnd - now);
        }
    }

    /// <summary>
    /// Runs one bounded periodic cleanup sweep. Exposed for deterministic tests;
    /// production calls it from the single manager-level timer every 60 seconds.
    /// </summary>
    public int RunPeriodicCleanup()
    {
        lock (_gate)
        {
            return RemoveExpiredLocked(_timeProvider.GetUtcNow(), _maxCleanupPerSweep);
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
    }

    private void RecordCapacityThresholdsLocked(DateTimeOffset now)
    {
        if (_entries.Count >= _capacity)
        {
            PlatformAuthRateLimitMetrics.RecordCapacityEvent(
                _endpoint,
                _partitionType,
                _rateLimitNamespace,
                "100");
            LogThrottledLocked(
                "capacity_100",
                now,
                LogLevel.Warning,
                "capacity reached 100%");
            return;
        }

        if ((long)_entries.Count * 100 >= (long)_capacity * 80)
        {
            PlatformAuthRateLimitMetrics.RecordCapacityEvent(
                _endpoint,
                _partitionType,
                _rateLimitNamespace,
                "80");
            LogThrottledLocked(
                "capacity_80",
                now,
                LogLevel.Warning,
                "capacity reached 80%");
        }
    }

    private int RemoveExpiredLocked(DateTimeOffset now, int maxScan)
    {
        var scanned = 0;
        var removed = 0;
        while (scanned < maxScan && _queue.Count > 0)
        {
            var item = _queue.Dequeue();
            scanned++;
            if (!_entries.TryGetValue(item.Key, out var current)
                || !ReferenceEquals(current, item.Entry))
            {
                continue;
            }

            if (now >= item.Entry.WindowEnd)
            {
                _entries.Remove(item.Key);
                removed++;
            }
            else
            {
                _queue.Enqueue(item);
            }
        }

        return removed;
    }

    private void ResetIfExpired(WindowEntry entry, DateTimeOffset now)
    {
        if (now >= entry.WindowEnd)
        {
            entry.Count = 0;
            entry.WindowEnd = now + _window;
        }
    }

    private void LogThrottledLocked(
        string key,
        DateTimeOffset now,
        LogLevel level,
        string detail)
    {
        if (_logger is null)
        {
            return;
        }

        if (_lastLogAt.TryGetValue(key, out var last) && now - last < _cleanupInterval)
        {
            return;
        }

        if (!_logger.IsEnabled(level))
        {
            return;
        }

        _lastLogAt[key] = now;
        _logger.Log(
            level,
            "PLT-233 rate limit event: endpoint={Endpoint} partition={PartitionType} namespace={Namespace} detail={Detail} at={Timestamp}",
            _endpoint,
            _partitionType,
            _rateLimitNamespace,
            detail,
            now);
    }
}

/// <summary>
/// One fixed, bounded shared window used only for unknown refresh tokens.
/// It does not create per-token partitions.
/// </summary>
public sealed class SharedFixedWindowRateLimiter
{
    private readonly object _gate = new();
    private readonly string _endpoint;
    private readonly string _partitionType;
    private readonly string _rateLimitNamespace;
    private readonly int _permitLimit;
    private readonly TimeSpan _window;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger? _logger;
    private readonly TimeSpan _logInterval = TimeSpan.FromSeconds(60);
    private DateTimeOffset? _windowEnd;
    private DateTimeOffset? _lastLogAt;
    private int _count;

    public SharedFixedWindowRateLimiter(
        string endpoint,
        string partitionType,
        string rateLimitNamespace,
        int permitLimit,
        TimeSpan window,
        TimeProvider timeProvider,
        ILogger? logger = null)
    {
        if (permitLimit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(permitLimit), "Permit limit must be at least 1.");
        }

        if (window <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(window), "Window must be positive.");
        }

        _endpoint = endpoint;
        _partitionType = partitionType;
        _rateLimitNamespace = rateLimitNamespace;
        _permitLimit = permitLimit;
        _window = window;
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger;
    }

    public RateLimitDecision TryAcquire()
    {
        lock (_gate)
        {
            var now = _timeProvider.GetUtcNow();
            if (_windowEnd is null || now >= _windowEnd.Value)
            {
                _windowEnd = now + _window;
                _count = 0;
            }

            if (_count < _permitLimit)
            {
                _count++;
                return new RateLimitDecision(true, RateLimitDecisionReason.Allowed, _windowEnd.Value - now);
            }

            PlatformAuthRateLimitMetrics.RecordRejection(
                _endpoint,
                _partitionType,
                _rateLimitNamespace,
                "window_limit");

            if (_logger is not null
                && (_lastLogAt is null || now - _lastLogAt.Value >= _logInterval))
            {
                _lastLogAt = now;
                _logger.LogWarning(
                    "PLT-233 rate limit rejection: endpoint={Endpoint} partition={PartitionType} namespace={Namespace} reason={Reason} at={Timestamp}",
                    _endpoint,
                    _partitionType,
                    _rateLimitNamespace,
                    "window_limit",
                    now);
            }

            return new RateLimitDecision(
                false,
                RateLimitDecisionReason.WindowLimitExceeded,
                _windowEnd.Value - now);
        }
    }
}
