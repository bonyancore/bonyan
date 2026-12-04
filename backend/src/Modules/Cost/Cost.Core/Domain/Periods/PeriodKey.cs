using System.Globalization;

namespace Construction.Cost.Core.Domain.Periods;

/// <summary>
/// A calendar month in the tenant's own time zone (spec 08 §5.4). The month a posting belongs to is
/// decided by the date as the tenant sees it, so a UTC instant near midnight can belong to the
/// previous or the next month depending on the tenant's offset and daylight-saving rules.
/// </summary>
public readonly record struct PeriodKey
{
    private PeriodKey(int year, int month)
    {
        Year = year;
        Month = month;
    }

    public int Year { get; }

    public int Month { get; }

    /// <summary>Builds a key from an explicit year and month.</summary>
    public static PeriodKey FromYearMonth(int year, int month)
    {
        if (year is < 1 or > 9999)
        {
            throw new ArgumentOutOfRangeException(nameof(year), year, "Year is out of range.");
        }

        if (month is < 1 or > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(month), month, "Month must be between 1 and 12.");
        }

        return new PeriodKey(year, month);
    }

    /// <summary>
    /// The month that <paramref name="instant"/> falls in for a tenant in
    /// <paramref name="timeZoneId"/>. The instant is converted to the tenant's local time first, so
    /// daylight-saving transitions are honoured by the platform's own time-zone database.
    /// </summary>
    public static PeriodKey FromInstant(DateTimeOffset instant, string timeZoneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZoneId);

        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        var local = TimeZoneInfo.ConvertTime(instant, zone);

        return new PeriodKey(local.Year, local.Month);
    }

    /// <summary>The first instant of this month in the tenant's time zone, as UTC.</summary>
    public DateTimeOffset StartUtc(string timeZoneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZoneId);

        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        var localStart = new DateTime(Year, Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        var offset = zone.GetUtcOffset(localStart);

        return new DateTimeOffset(localStart, offset).ToUniversalTime();
    }

    /// <summary>The exclusive end of this month in the tenant's time zone, as UTC.</summary>
    public DateTimeOffset EndUtc(string timeZoneId) => Next().StartUtc(timeZoneId);

    public PeriodKey Next() => Month == 12
        ? new PeriodKey(Year + 1, 1)
        : new PeriodKey(Year, Month + 1);

    public PeriodKey Previous() => Month == 1
        ? new PeriodKey(Year - 1, 12)
        : new PeriodKey(Year, Month - 1);

    /// <summary>Ordering key, so "the latest closed period" is a plain comparison.</summary>
    public int Ordinal => (Year * 12) + Month;

    public bool IsBefore(PeriodKey other) => Ordinal < other.Ordinal;

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Year:D4}-{Month:D2}");
}
