using System.Collections.Concurrent;
using Construction.Kernel.Users;
using Microsoft.Extensions.Logging;

namespace Construction.Core.Integration.Tests.Telemetry;

internal sealed record CapturedLogEntry(LogLevel Level, string Message);

/// <summary>
/// Captures every log entry the services emit so a test can assert on the actual signal.
/// </summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentBag<CapturedLogEntry> _entries = [];

    public IReadOnlyCollection<CapturedLogEntry> Entries => _entries;

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(_entries);

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(ConcurrentBag<CapturedLogEntry> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (state is not null)
            {
                entries.Add(new CapturedLogEntry(logLevel, formatter(state, exception)));
            }
        }
    }
}

internal sealed class TelemetryFixedUserContext(Guid userId) : IUserContext
{
    public bool IsAuthenticated => true;

    public Guid? UserId => userId;
}
