using System.Diagnostics.Metrics;
using Construction.Platform.Api.RateLimiting;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Construction.Api.Tests.RateLimiting;

public sealed class BoundedFixedWindowRateLimiterTests
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    [Fact]
    public void TryAcquire_EnforcesPermitLimitWithinWindow_AndResetsLazily()
    {
        var time = new FakeTimeProvider();
        using var limiter = CreateLimiter(time, permitLimit: 2, capacity: 10, enableTimer: false);

        Assert.True(limiter.TryAcquire("key-a").Allowed);
        Assert.True(limiter.TryAcquire("key-a").Allowed);
        var rejected = limiter.TryAcquire("key-a");

        Assert.False(rejected.Allowed);
        Assert.Equal(RateLimitDecisionReason.WindowLimitExceeded, rejected.Reason);
        Assert.True(rejected.RetryAfter > TimeSpan.Zero);
        Assert.True(rejected.RetryAfter <= Window);

        time.Advance(Window + TimeSpan.FromSeconds(1));
        Assert.True(limiter.TryAcquire("key-a").Allowed);
    }

    [Fact]
    public void CapacityLimit_RejectsNewPartition_ButExistingActivePartitionsContinue()
    {
        var time = new FakeTimeProvider();
        using var limiter = CreateLimiter(time, permitLimit: 5, capacity: 2, enableTimer: false);

        Assert.True(limiter.TryAcquire("k1").Allowed);
        Assert.True(limiter.TryAcquire("k2").Allowed);

        var rejected = limiter.TryAcquire("k3");
        Assert.False(rejected.Allowed);
        Assert.Equal(RateLimitDecisionReason.CapacityExhausted, rejected.Reason);
        Assert.Equal(2, limiter.PartitionCount);

        Assert.True(limiter.TryAcquire("k1").Allowed);
        Assert.True(limiter.TryAcquire("k2").Allowed);
        Assert.Equal(2, limiter.PartitionCount);
    }

    [Fact]
    public void PeriodicCleanup_RemovesOnlyExpiredEntries_AndIsBoundedPerSweep()
    {
        var time = new FakeTimeProvider();
        using var limiter = new BoundedFixedWindowRateLimiter(
            "tenant-login",
            "ip",
            "tenant",
            permitLimit: 5,
            Window,
            capacity: 10,
            time,
            logger: null,
            cleanupIntervalSeconds: 60,
            maxCleanupPerSweep: 3,
            maxPressureCleanupScan: 3,
            enableTimer: false);

        for (var i = 0; i < 10; i++)
        {
            Assert.True(limiter.TryAcquire($"k{i}").Allowed);
        }

        time.Advance(Window + TimeSpan.FromSeconds(1));

        Assert.Equal(3, limiter.RunPeriodicCleanup());
        Assert.Equal(7, limiter.PartitionCount);
        Assert.Equal(3, limiter.RunPeriodicCleanup());
        Assert.Equal(4, limiter.PartitionCount);
        Assert.Equal(3, limiter.RunPeriodicCleanup());
        Assert.Equal(1, limiter.PartitionCount);
    }

    [Fact]
    public void CapacityPressureCleanup_IsBounded_AndMakesRoomOnlyForExpiredEntries()
    {
        var time = new FakeTimeProvider();
        using var limiter = new BoundedFixedWindowRateLimiter(
            "tenant-login",
            "ip",
            "tenant",
            permitLimit: 5,
            Window,
            capacity: 3,
            time,
            logger: null,
            cleanupIntervalSeconds: 60,
            maxCleanupPerSweep: 10,
            maxPressureCleanupScan: 1,
            enableTimer: false);

        Assert.True(limiter.TryAcquire("k1").Allowed);
        Assert.True(limiter.TryAcquire("k2").Allowed);
        Assert.True(limiter.TryAcquire("k3").Allowed);
        time.Advance(Window + TimeSpan.FromSeconds(1));

        // Only one expired entry may be scanned/removed under pressure.
        Assert.True(limiter.TryAcquire("k4").Allowed);
        Assert.Equal(3, limiter.PartitionCount);
    }

    [Fact]
    public void CapacityPressureCleanup_DoesNotEvictActivePartitions()
    {
        var time = new FakeTimeProvider();
        using var limiter = CreateLimiter(time, permitLimit: 5, capacity: 2, enableTimer: false);

        Assert.True(limiter.TryAcquire("active-1").Allowed);
        Assert.True(limiter.TryAcquire("active-2").Allowed);

        for (var i = 0; i < 20; i++)
        {
            var decision = limiter.TryAcquire($"new-{i}");
            Assert.False(decision.Allowed);
            Assert.Equal(RateLimitDecisionReason.CapacityExhausted, decision.Reason);
        }

        Assert.Equal(2, limiter.PartitionCount);
        Assert.True(limiter.TryAcquire("active-1").Allowed);
        Assert.True(limiter.TryAcquire("active-2").Allowed);
    }

    [Fact]
    public void ManyDistinctKeys_NeverGrowPastCapacity()
    {
        var time = new FakeTimeProvider();
        using var limiter = CreateLimiter(time, permitLimit: 5, capacity: 5, enableTimer: false);

        for (var i = 0; i < 1000; i++)
        {
            limiter.TryAcquire($"key-{i}");
        }

        Assert.Equal(5, limiter.PartitionCount);
    }

    [Fact]
    public async Task ConcurrentIncrements_AreAtomic()
    {
        var time = new FakeTimeProvider();
        using var limiter = CreateLimiter(time, permitLimit: 100, capacity: 1, enableTimer: false);

        var allowed = 0;
        await Task.WhenAll(Enumerable.Range(0, 200).Select(_ => Task.Run(() =>
        {
            if (limiter.TryAcquire("shared").Allowed)
            {
                Interlocked.Increment(ref allowed);
            }
        })));

        Assert.Equal(100, allowed);
    }

    [Fact]
    public async Task ConcurrentExpirationAndReset_IsSafe()
    {
        var time = new FakeTimeProvider();
        using var limiter = CreateLimiter(time, permitLimit: 50, capacity: 1, enableTimer: false);

        Assert.True(limiter.TryAcquire("shared").Allowed);
        time.Advance(Window + TimeSpan.FromSeconds(1));

        var allowed = 0;
        await Task.WhenAll(Enumerable.Range(0, 200).Select(_ => Task.Run(() =>
        {
            if (limiter.TryAcquire("shared").Allowed)
            {
                Interlocked.Increment(ref allowed);
            }
        })));

        Assert.Equal(50, allowed);
        Assert.Equal(1, limiter.PartitionCount);
    }

    [Fact]
    public void CapacityExhaustion_HasDistinctMetricsAndThrottledLogs()
    {
        var time = new FakeTimeProvider();
        var logger = new ListLogger();
        using var limiter = new BoundedFixedWindowRateLimiter(
            "tenant-login",
            "ip",
            "tenant",
            permitLimit: 10,
            Window,
            capacity: 1,
            time,
            logger,
            enableTimer: false);

        var events = CaptureMetrics(() =>
        {
            Assert.True(limiter.TryAcquire("k1").Allowed);
            for (var i = 0; i < 100; i++)
            {
                var rejected = limiter.TryAcquire($"new-{i}");
                Assert.Equal(RateLimitDecisionReason.CapacityExhausted, rejected.Reason);
            }
        });

        Assert.Contains(events, e => e.Instrument == "plt233_rate_limit_rejections_total"
            && e.Tags.GetValueOrDefault("reason") == "capacity_exhausted");
        Assert.Contains(events, e => e.Instrument == "plt233_rate_limit_capacity_events_total"
            && e.Tags.GetValueOrDefault("level") == "100");
        Assert.True(logger.Messages.Count(m => m.Contains("capacity exhaustion", StringComparison.Ordinal)) <= 1);
    }

    [Fact]
    public void OrdinaryWindowRejection_IsDistinctFromCapacityExhaustion()
    {
        var time = new FakeTimeProvider();
        using var limiter = CreateLimiter(time, permitLimit: 1, capacity: 10, enableTimer: false);

        var events = CaptureMetrics(() =>
        {
            Assert.True(limiter.TryAcquire("k1").Allowed);
            var rejected = limiter.TryAcquire("k1");
            Assert.Equal(RateLimitDecisionReason.WindowLimitExceeded, rejected.Reason);
        });

        Assert.Contains(events, e => e.Instrument == "plt233_rate_limit_rejections_total"
            && e.Tags.GetValueOrDefault("reason") == "window_limit");
        Assert.DoesNotContain(events, e => e.Tags.GetValueOrDefault("reason") == "capacity_exhausted");
    }

    [Fact]
    public void CapacityThreshold_EmitsEightyAndHundredPercentEvents_WithThrottledLogs()
    {
        var time = new FakeTimeProvider();
        var logger = new ListLogger();
        using var limiter = new BoundedFixedWindowRateLimiter(
            "tenant-login",
            "ip",
            "tenant",
            permitLimit: 10,
            Window,
            capacity: 10,
            time,
            logger,
            enableTimer: false);

        var events = CaptureMetrics(() =>
        {
            for (var i = 0; i < 7; i++)
            {
                Assert.True(limiter.TryAcquire($"k{i}").Allowed);
            }

            Assert.True(limiter.TryAcquire("k7").Allowed);
            Assert.True(limiter.TryAcquire("k8").Allowed);
            Assert.True(limiter.TryAcquire("k9").Allowed);
        });

        Assert.Contains(events, e => e.Instrument == "plt233_rate_limit_capacity_events_total"
            && e.Tags.GetValueOrDefault("level") == "80");
        Assert.Contains(events, e => e.Instrument == "plt233_rate_limit_capacity_events_total"
            && e.Tags.GetValueOrDefault("level") == "100");
        Assert.True(logger.Messages.Count <= 2);
    }

    [Fact]
    public void OneManagerTimer_IsUsedForManyPartitions_NoPerPartitionTimers()
    {
        var time = new FakeTimeProvider();
        using var limiter = CreateLimiter(time, permitLimit: 5, capacity: 100, enableTimer: true);

        for (var i = 0; i < 50; i++)
        {
            Assert.True(limiter.TryAcquire($"k{i}").Allowed);
        }

        Assert.Equal(1, time.TimerCreateCount);
    }

    [Fact]
    public void SharedInvalidRefreshBucket_IsOneFixedWindow()
    {
        var time = new FakeTimeProvider();
        var limiter = new SharedFixedWindowRateLimiter(
            "tenant-refresh",
            "invalid_refresh",
            "tenant",
            permitLimit: 20,
            Window,
            time);

        for (var i = 0; i < 20; i++)
        {
            Assert.True(limiter.TryAcquire().Allowed);
        }

        var rejected = limiter.TryAcquire();
        Assert.False(rejected.Allowed);
        Assert.Equal(RateLimitDecisionReason.WindowLimitExceeded, rejected.Reason);
        Assert.True(rejected.RetryAfter > TimeSpan.Zero);

        time.Advance(Window + TimeSpan.FromSeconds(1));
        Assert.True(limiter.TryAcquire().Allowed);
    }

    private static BoundedFixedWindowRateLimiter CreateLimiter(
        FakeTimeProvider time,
        int permitLimit,
        int capacity,
        bool enableTimer) =>
        new(
            "tenant-login",
            "ip",
            "tenant",
            permitLimit,
            Window,
            capacity,
            time,
            logger: null,
            enableTimer: enableTimer);

    private sealed record MetricEvent(string Instrument, IReadOnlyDictionary<string, string?> Tags);

    private static List<MetricEvent> CaptureMetrics(Action action)
    {
        var events = new List<MetricEvent>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == "Construction.Platform"
                && instrument.Name.StartsWith("plt233_", StringComparison.Ordinal))
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, _, tags, _) =>
        {
            var map = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var tag in tags)
            {
                map[tag.Key] = tag.Value?.ToString();
            }

            lock (events)
            {
                events.Add(new MetricEvent(instrument.Name, map));
            }
        });
        listener.Start();
        action();
        return events;
    }

    private sealed class ListLogger : ILogger
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            lock (Messages)
            {
                Messages.Add(formatter(state, exception));
            }
        }
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);

        public int TimerCreateCount { get; private set; }

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan span) => _now = _now.Add(span);

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period)
        {
            TimerCreateCount++;
            return new FakeTimer();
        }

        private sealed class FakeTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
