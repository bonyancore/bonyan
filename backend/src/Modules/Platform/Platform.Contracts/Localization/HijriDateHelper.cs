using System.Globalization;
using System.Text;

namespace Construction.Platform.Contracts.Localization;

/// <summary>
/// Represents a validated Umm al-Qura Hijri calendar date (year/month/day).
/// </summary>
public readonly record struct HijriDate(int Year, int Month, int Day)
{
    public string ToIsoString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Year:D4}-{Month:D2}-{Day:D2}");

    public override string ToString() => ToIsoString();
}

/// <summary>
/// Hijri (Umm al-Qura) calendar conversion and bilingual formatting service (PLT-228).
/// </summary>
public interface IHijriCalendar
{
    DateOnly MinSupportedGregorianDate { get; }
    DateOnly MaxSupportedGregorianDate { get; }
    HijriDate MinSupportedHijriDate { get; }
    HijriDate MaxSupportedHijriDate { get; }

    HijriDate Today();
    HijriDate Today(TimeZoneInfo timeZone);
    bool IsInSupportedRange(DateOnly gregorianDate);
    bool TryToHijri(DateOnly gregorianDate, out HijriDate hijriDate);
    HijriDate ToHijri(DateOnly gregorianDate);
    bool TryToGregorian(int hijriYear, int hijriMonth, int hijriDay, out DateOnly gregorianDate);
    DateOnly ToGregorian(int hijriYear, int hijriMonth, int hijriDay);
    DateOnly ToGregorian(HijriDate hijriDate);
    string Format(HijriDate hijriDate, string locale = "ar", bool useArabicIndicDigits = false);
    string Format(DateOnly gregorianDate, string locale = "ar", bool useArabicIndicDigits = false);
}

/// <summary>
/// Deterministic <see cref="UmAlQuraCalendar"/> wrapper using an injected <see cref="TimeProvider"/>
/// for current-date queries, safe bounds enforcement, and bilingual AR/EN month formatting.
/// </summary>
public sealed class HijriDateHelper : IHijriCalendar
{
    private static readonly UmAlQuraCalendar Calendar = new();

    private static readonly string[] ArabicMonthNames =
    [
        "محرم",
        "صفر",
        "ربيع الأول",
        "ربيع الآخر",
        "جمادى الأولى",
        "جمادى الآخرة",
        "رجب",
        "شعبان",
        "رمضان",
        "شوال",
        "ذو القعدة",
        "ذو الحجة"
    ];

    private static readonly string[] EnglishMonthNames =
    [
        "Muharram",
        "Safar",
        "Rabi' al-Awwal",
        "Rabi' al-Thani",
        "Jumada al-Ula",
        "Jumada al-Akhirah",
        "Rajab",
        "Sha'ban",
        "Ramadan",
        "Shawwal",
        "Dhu al-Qi'dah",
        "Dhu al-Hijjah"
    ];

    private readonly TimeProvider _clock;

    public HijriDateHelper(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        MinSupportedGregorianDate = DateOnly.FromDateTime(Calendar.MinSupportedDateTime);
        MaxSupportedGregorianDate = DateOnly.FromDateTime(Calendar.MaxSupportedDateTime);
        MinSupportedHijriDate = ReadHijri(Calendar.MinSupportedDateTime);
        MaxSupportedHijriDate = ReadHijri(Calendar.MaxSupportedDateTime);
    }

    public DateOnly MinSupportedGregorianDate { get; }
    public DateOnly MaxSupportedGregorianDate { get; }
    public HijriDate MinSupportedHijriDate { get; }
    public HijriDate MaxSupportedHijriDate { get; }

    public HijriDate Today() => Today(TimeZoneInfo.Utc);

    public HijriDate Today(TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);
        var zoned = TimeZoneInfo.ConvertTime(_clock.GetUtcNow(), timeZone);
        return ToHijri(DateOnly.FromDateTime(zoned.DateTime));
    }

    public bool IsInSupportedRange(DateOnly gregorianDate) =>
        gregorianDate >= MinSupportedGregorianDate && gregorianDate <= MaxSupportedGregorianDate;

    public bool TryToHijri(DateOnly gregorianDate, out HijriDate hijriDate)
    {
        if (!IsInSupportedRange(gregorianDate))
        {
            hijriDate = default;
            return false;
        }

        hijriDate = ReadHijri(gregorianDate.ToDateTime(TimeOnly.MinValue));
        return true;
    }

    public HijriDate ToHijri(DateOnly gregorianDate)
    {
        if (!TryToHijri(gregorianDate, out var hijriDate))
        {
            throw new ArgumentOutOfRangeException(
                nameof(gregorianDate),
                gregorianDate,
                $"Date must be within Umm al-Qura calendar bounds ({MinSupportedGregorianDate:yyyy-MM-dd} to {MaxSupportedGregorianDate:yyyy-MM-dd}).");
        }

        return hijriDate;
    }

    public bool TryToGregorian(int hijriYear, int hijriMonth, int hijriDay, out DateOnly gregorianDate)
    {
        gregorianDate = default;

        if (hijriYear < MinSupportedHijriDate.Year || hijriYear > MaxSupportedHijriDate.Year)
        {
            return false;
        }

        if (hijriMonth is < 1 or > 12)
        {
            return false;
        }

        int maxDay;
        try
        {
            maxDay = Calendar.GetDaysInMonth(hijriYear, hijriMonth, UmAlQuraCalendar.UmAlQuraEra);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }

        if (hijriDay < 1 || hijriDay > maxDay)
        {
            return false;
        }

        try
        {
            var dt = Calendar.ToDateTime(hijriYear, hijriMonth, hijriDay, 0, 0, 0, 0, UmAlQuraCalendar.UmAlQuraEra);
            var candidate = DateOnly.FromDateTime(dt);
            if (!IsInSupportedRange(candidate))
            {
                return false;
            }

            gregorianDate = candidate;
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    public DateOnly ToGregorian(int hijriYear, int hijriMonth, int hijriDay)
    {
        if (!TryToGregorian(hijriYear, hijriMonth, hijriDay, out var gregorianDate))
        {
            throw new ArgumentOutOfRangeException(
                nameof(hijriYear),
                $"{hijriYear:D4}-{hijriMonth:D2}-{hijriDay:D2}",
                $"Hijri date is invalid or outside Umm al-Qura bounds ({MinSupportedHijriDate} to {MaxSupportedHijriDate}).");
        }

        return gregorianDate;
    }

    public DateOnly ToGregorian(HijriDate hijriDate) =>
        ToGregorian(hijriDate.Year, hijriDate.Month, hijriDate.Day);

    public string Format(HijriDate hijriDate, string locale = "ar", bool useArabicIndicDigits = false)
    {
        if (hijriDate.Month is < 1 or > 12 || hijriDate.Day is < 1 or > 30)
        {
            throw new ArgumentOutOfRangeException(nameof(hijriDate), hijriDate, "Invalid Hijri date.");
        }

        // Validate day against the Umm al-Qura month table when within supported bounds.
        _ = ToGregorian(hijriDate);

        var isArabic = !string.IsNullOrWhiteSpace(locale)
            && locale.Trim().StartsWith("ar", StringComparison.OrdinalIgnoreCase);

        var monthName = isArabic
            ? ArabicMonthNames[hijriDate.Month - 1]
            : EnglishMonthNames[hijriDate.Month - 1];

        var formatted = isArabic
            ? string.Create(CultureInfo.InvariantCulture, $"{hijriDate.Day} {monthName} {hijriDate.Year} هـ")
            : string.Create(CultureInfo.InvariantCulture, $"{hijriDate.Day} {monthName} {hijriDate.Year} AH");

        return useArabicIndicDigits ? ToArabicIndicDigits(formatted) : formatted;
    }

    public string Format(DateOnly gregorianDate, string locale = "ar", bool useArabicIndicDigits = false) =>
        Format(ToHijri(gregorianDate), locale, useArabicIndicDigits);

    public static string ToArabicIndicDigits(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            sb.Append(ch is >= '0' and <= '9' ? (char)('\u0660' + (ch - '0')) : ch);
        }

        return sb.ToString();
    }

    private static HijriDate ReadHijri(DateTime dt) =>
        new(
            Calendar.GetYear(dt),
            Calendar.GetMonth(dt),
            Calendar.GetDayOfMonth(dt));
}
