using Cronos;

namespace Construction.Platform.Infrastructure.Jobs.Runner;

/// <summary>
/// Full 5-field standard cron schedule backed by Cronos (PLT-212 / PLT-231 / PLT-235).
/// Evaluated in the tenant's time zone (spec 01 §4.14: the schedule is tenant-local), with
/// DST-safe next-due and missed-window catch-up calculation.
/// </summary>
public sealed class CronSchedule
{
    private readonly CronExpression _expression;

    public string Expression { get; }

    private CronSchedule(string expression, CronExpression parsed)
    {
        Expression = expression;
        _expression = parsed;
    }

    public static CronSchedule Parse(string? expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            throw new NotSupportedException("A cron expression is required.");
        }

        var trimmed = expression.Trim();
        try
        {
            var parsed = CronExpression.Parse(trimmed, CronFormat.Standard);
            return new CronSchedule(trimmed, parsed);
        }
        catch (CronFormatException ex)
        {
            throw new NotSupportedException(
                $"Cron '{expression}' is not a valid 5-field standard cron expression: {ex.Message}",
                ex);
        }
    }

    /// <summary>
    /// Start of the local scheduled window at or immediately before <paramref name="nowUtc"/>,
    /// expressed in UTC. Used as the idempotency key so one window executes at most once (BR-PLT-140).
    /// </summary>
    public DateTimeOffset WindowStart(DateTimeOffset nowUtc, string? timeZoneId)
    {
        var truncated = TruncateToMinute(nowUtc);
        var zone = ResolveZone(timeZoneId);
        var probe = truncated.AddMinutes(-1);
        var next = _expression.GetNextOccurrence(probe, zone, inclusive: false);
        if (next == truncated)
        {
            return next.Value;
        }

        return GetLatestDueWindow(truncated, timeZoneId) ?? truncated;
    }

    /// <summary>True when <paramref name="nowUtc"/> falls inside a minute matched by the schedule.</summary>
    public bool IsDue(DateTimeOffset nowUtc, string? timeZoneId)
    {
        var truncated = TruncateToMinute(nowUtc);
        var zone = ResolveZone(timeZoneId);
        var next = _expression.GetNextOccurrence(truncated.AddMinutes(-1), zone, inclusive: false);
        return next.HasValue && next.Value == truncated;
    }

    /// <summary>Returns the next occurrence strictly after <paramref name="afterUtc"/>.</summary>
    public DateTimeOffset? GetNextOccurrence(DateTimeOffset afterUtc, string? timeZoneId)
    {
        var zone = ResolveZone(timeZoneId);
        return _expression.GetNextOccurrence(afterUtc, zone, inclusive: false);
    }

    /// <summary>
    /// Returns the most recent scheduled occurrence at or before <paramref name="nowUtc"/> within
    /// <paramref name="lookback"/>, or <c>null</c> if none falls in that window.
    /// </summary>
    public DateTimeOffset? GetLatestDueWindow(
        DateTimeOffset nowUtc,
        string? timeZoneId,
        TimeSpan? lookback = null)
    {
        var truncated = TruncateToMinute(nowUtc);
        var since = truncated.Subtract(lookback ?? TimeSpan.FromDays(32));
        var missed = GetMissedOccurrences(since, truncated, timeZoneId, maxCatchUp: int.MaxValue);
        return missed.Count > 0 ? missed[^1] : null;
    }

    /// <summary>
    /// Returns scheduled occurrences in <c>(sinceExclusiveUtc, upToInclusiveUtc]</c>, capped to the
    /// most recent <paramref name="maxCatchUp"/> occurrences in chronological order.
    /// </summary>
    public IReadOnlyList<DateTimeOffset> GetMissedOccurrences(
        DateTimeOffset sinceExclusiveUtc,
        DateTimeOffset upToInclusiveUtc,
        string? timeZoneId,
        int maxCatchUp = 5)
    {
        if (maxCatchUp <= 0 || upToInclusiveUtc <= sinceExclusiveUtc)
        {
            return [];
        }

        var zone = ResolveZone(timeZoneId);
        var upperBound = TruncateToMinute(upToInclusiveUtc);
        var occurrences = _expression
            .GetOccurrences(sinceExclusiveUtc, upperBound, zone, fromInclusive: false, toInclusive: true)
            .ToList();

        if (occurrences.Count <= maxCatchUp)
        {
            return occurrences;
        }

        return occurrences.Skip(occurrences.Count - maxCatchUp).ToList();
    }

    private static DateTimeOffset TruncateToMinute(DateTimeOffset value) =>
        new(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0, value.Offset);

    private static TimeZoneInfo ResolveZone(string? timeZoneId) =>
        string.IsNullOrWhiteSpace(timeZoneId)
            ? TimeZoneInfo.Utc
            : TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
}
