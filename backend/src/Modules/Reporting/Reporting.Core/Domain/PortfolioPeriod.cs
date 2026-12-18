namespace Construction.Reporting.Core.Domain;

public static class PortfolioPeriodResolver
{
    public static readonly string[] AllowedPeriods = ["week", "month", "quarter", "year"];
    public static readonly string[] AllowedStatuses =
    [
        "draft", "setup", "active", "on_hold", "closing", "closed", "cancelled"
    ];
    public static readonly string[] AllowedSortFields =
    [
        "name", "code", "status", "contractValue", "plannedCompletionDate", "physicalProgress", "health", "lastActivity"
    ];

    public static (DateOnly From, DateOnly To) Resolve(string period, DateOnly? from, DateOnly? to, DateOnly today)
    {
        var (defaultFrom, defaultTo) = period switch
        {
            "week" => (StartOfWeek(today), StartOfWeek(today).AddDays(6)),
            "quarter" => (StartOfQuarter(today), EndOfQuarter(today)),
            "year" => (new DateOnly(today.Year, 1, 1), new DateOnly(today.Year, 12, 31)),
            _ => (new DateOnly(today.Year, today.Month, 1), LastDayOfMonth(today)),
        };

        var resolvedFrom = from ?? defaultFrom;
        var resolvedTo = to ?? defaultTo;
        return (resolvedFrom, resolvedTo);
    }

    public static string? Validate(CompanyPortfolioValidationInput input)
    {
        if (input.Period is not null && !AllowedPeriods.Contains(input.Period, StringComparer.OrdinalIgnoreCase))
            return "period";
        if (input.ProjectStatus is not null && !AllowedStatuses.Contains(input.ProjectStatus, StringComparer.OrdinalIgnoreCase))
            return "projectStatus";
        if (input.Search is not null && input.Search.Trim().Length > 100)
            return "search";
        if (input.Page is not null && input.Page < 1)
            return "page";
        if (input.PageSize is not null && (input.PageSize < 1 || input.PageSize > 100))
            return "pageSize";
        if (input.SortBy is not null && !AllowedSortFields.Contains(input.SortBy, StringComparer.OrdinalIgnoreCase))
            return "sortBy";
        if (input.SortDirection is not null && !string.Equals(input.SortDirection, "asc", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(input.SortDirection, "desc", StringComparison.OrdinalIgnoreCase))
            return "sortDirection";
        if (input.From is not null && input.To is not null && input.From > input.To)
            return "dateRange";
        if (input.From is not null && input.To is not null)
        {
            var span = input.To.Value.DayNumber - input.From.Value.DayNumber;
            if (span > 1826)
                return "dateRange";
        }
        return null;
    }

    private static DateOnly StartOfWeek(DateOnly date)
    {
        var diff = ((int)date.DayOfWeek + 6) % 7;
        return date.AddDays(-diff);
    }

    private static DateOnly LastDayOfMonth(DateOnly date) =>
        new(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));

    private static DateOnly StartOfQuarter(DateOnly date)
    {
        var quarter = (date.Month - 1) / 3;
        var month = quarter * 3 + 1;
        return new DateOnly(date.Year, month, 1);
    }

    private static DateOnly EndOfQuarter(DateOnly date)
    {
        var quarter = (date.Month - 1) / 3;
        var month = quarter * 3 + 3;
        return new DateOnly(date.Year, month, DateTime.DaysInMonth(date.Year, month));
    }
}

public sealed record CompanyPortfolioValidationInput(
    string? Period,
    DateOnly? From,
    DateOnly? To,
    string? ProjectStatus,
    string? Search,
    int? Page,
    int? PageSize,
    string? SortBy,
    string? SortDirection);