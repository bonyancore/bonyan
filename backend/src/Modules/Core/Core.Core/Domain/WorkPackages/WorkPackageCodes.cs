namespace Construction.Core.Core.Domain.WorkPackages;

/// <summary>BR-COR-19: the default code is &lt;zoneCode&gt;-&lt;tradeCode&gt;, or the trade code alone.</summary>
public static class WorkPackageCodes
{
    /// <summary>
    /// Returns a free code and reserves it in <paramref name="taken"/>. Archived work packages keep their
    /// code, so a repeat gets a numeric suffix.
    /// </summary>
    public static string Next(string tradeCode, string? zoneCode, ISet<string> taken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tradeCode);
        ArgumentNullException.ThrowIfNull(taken);

        var baseCode = string.IsNullOrWhiteSpace(zoneCode) ? tradeCode : $"{zoneCode}-{tradeCode}";
        var code = baseCode;
        for (var n = 2; !taken.Add(code); n++)
        {
            code = $"{baseCode}-{n}";
        }

        return code;
    }
}
