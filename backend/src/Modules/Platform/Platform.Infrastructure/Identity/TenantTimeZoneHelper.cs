using Construction.Kernel;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// Resolves tenant-local business dates using <see cref="IClock"/> and the tenant's configured
/// timezone (default <c>Africa/Cairo</c> per Spec 00 §3). Never uses <c>DateTime.UtcNow.Date</c>.
/// </summary>
public static class TenantTimeZoneHelper
{
    public const string DefaultTimeZoneId = "Africa/Cairo";
    private const string WindowsEgyptTimeZoneId = "Egypt Standard Time";

    public static DateOnly GetTenantToday(IClock clock, string? tenantTimeZone)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var tz = ResolveTimeZone(tenantTimeZone);
        var localNow = TimeZoneInfo.ConvertTime(clock.UtcNow, tz);
        return DateOnly.FromDateTime(localNow.DateTime);
    }

    public static TimeZoneInfo ResolveTimeZone(string? timeZoneId)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId)
            && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId.Trim(), out var configured))
        {
            return configured;
        }

        if (TimeZoneInfo.TryFindSystemTimeZoneById(DefaultTimeZoneId, out var cairoIana))
        {
            return cairoIana;
        }

        if (TimeZoneInfo.TryFindSystemTimeZoneById(WindowsEgyptTimeZoneId, out var cairoWindows))
        {
            return cairoWindows;
        }

        return TimeZoneInfo.Utc;
    }
}
