using System.Globalization;

namespace Construction.Platform.Infrastructure.Jobs.Runner;

/// <summary>
/// Parses scheduled job window timestamps from canonical <c>run_key</c> values
/// (<c>{job}:{tenantId:N}:{yyyyMMddTHHmm}</c>).
/// </summary>
internal static class JobRunKeyParser
{
    private const string WindowFormat = "yyyyMMdd'T'HHmm";

    public static DateTimeOffset? TryParseWindowUtc(string? runKey)
    {
        if (string.IsNullOrWhiteSpace(runKey))
        {
            return null;
        }

        var lastColon = runKey.LastIndexOf(':');
        if (lastColon < 0 || lastColon == runKey.Length - 1)
        {
            return null;
        }

        var token = runKey.AsSpan(lastColon + 1);
        if (DateTimeOffset.TryParseExact(
                token,
                WindowFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var windowUtc))
        {
            return windowUtc;
        }

        return null;
    }
}
