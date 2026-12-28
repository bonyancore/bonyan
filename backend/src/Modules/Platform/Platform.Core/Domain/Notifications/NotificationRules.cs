using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Construction.Kernel;

namespace Construction.Platform.Core.Domain.Notifications;

public sealed record QuietHours(TimeOnly From, TimeOnly To)
{
    public static QuietHours Default { get; } = new(new TimeOnly(21, 0), new TimeOnly(6, 30));

    /// <summary>Overnight windows and equal endpoints (all day) are supported.</summary>
    public bool Contains(TimeOnly localTime)
    {
        if (From == To)
        {
            return true;
        }

        return From < To
            ? localTime >= From && localTime < To
            : localTime >= From || localTime < To;
    }
}

/// <summary>
/// Notification policy rules (spec 01 §6.11 / BR-PLT-110…117). Pure functions so quiet hours,
/// dedupe, mandatory-channel and retry behavior are unit-testable without a database.
/// </summary>
public static partial class NotificationRules
{
    public static readonly TimeSpan DedupeWindow = TimeSpan.FromHours(24);

    public static readonly string[] MandatoryCategories = ["approval", "security"];

    public static readonly string[] KnownCategories =
    [
        "approval", "security", "system", "procurement", "site", "budget",
        "cashflow", "core", "account", "file", "contracts", "task", "cost"
    ];

    public static bool IsKnownCategory(string? category) =>
        category is not null && KnownCategories.Contains(category.Trim(), StringComparer.OrdinalIgnoreCase);

    public static bool IsMandatory(string? category) =>
        category is not null && MandatoryCategories.Contains(category, StringComparer.OrdinalIgnoreCase);

    /// <summary>Mandatory templates cannot be disabled by a preference (BR-PLT-112).</summary>
    public static bool ChannelAllowed(bool isMandatory, bool preferenceEnabled) =>
        isMandatory || preferenceEnabled;

    /// <summary>
    /// Failure classes that never succeed on retry (PLT-209 §13): a missing template, an invalid
    /// payload or an unknown recipient address is retried only by a new decision, not by the worker.
    /// </summary>
    private static readonly string[] PermanentFailureClasses =
    [
        "missing_template", "invalid_template", "invalid_parameters", "invalid_payload",
        "recipient_not_found", "invalid_recipient", "invalid_email", "unauthorized_recipient"
    ];

    public static bool IsPermanentFailure(string? errorClass) =>
        errorClass is not null &&
        PermanentFailureClasses.Contains(errorClass, StringComparer.OrdinalIgnoreCase);

    /// <summary>+1 min, +10 min, +1 h, then terminal (BR-PLT-115).</summary>
    public static (TimeSpan Delay, bool Terminal) RetrySchedule(int attempt) =>
        attempt switch
        {
            1 => (TimeSpan.FromMinutes(1), false),
            2 => (TimeSpan.FromMinutes(10), false),
            3 => (TimeSpan.FromHours(1), false),
            _ => (TimeSpan.Zero, true)
        };

    /// <summary>
    /// End of the quiet-hours window as a UTC instant, or null when now is outside the window.
    /// Uses the tenant/user time zone and is DST-aware through <see cref="TimeZoneInfo"/>.
    /// </summary>
    public static DateTimeOffset? QuietHoursEndUtc(
        QuietHours? hours,
        DateTimeOffset nowUtc,
        string? timeZoneId)
    {
        if (hours is null)
        {
            return null;
        }

        var zone = ResolveZone(timeZoneId);
        var local = TimeZoneInfo.ConvertTime(nowUtc, zone);
        var localTime = TimeOnly.FromDateTime(local.DateTime);

        if (!hours.Contains(localTime))
        {
            return null;
        }

        var targetDate = local.Date;
        if (hours.From >= hours.To)
        {
            targetDate = localTime >= hours.From ? local.Date.AddDays(1) : local.Date;
        }

        var target = new DateTime(
            targetDate.Year,
            targetDate.Month,
            targetDate.Day,
            hours.To.Hour,
            hours.To.Minute,
            0,
            DateTimeKind.Unspecified);

        var offset = zone.GetUtcOffset(target);
        return new DateTimeOffset(target, offset).ToUniversalTime();
    }

    /// <summary>
    /// Safe deep links only: an application-relative path or an https URL. Script/data schemes and
    /// protocol-relative URLs are rejected.
    /// </summary>
    public static Result<string> ValidateLink(string? link)
    {
        if (string.IsNullOrWhiteSpace(link))
        {
            return Result.Success(string.Empty);
        }

        if (link.StartsWith('/') && !link.StartsWith("//", StringComparison.Ordinal))
        {
            return Result.Success(link);
        }

        if (Uri.TryCreate(link, UriKind.Absolute, out var uri) &&
            string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Success(link);
        }

        return Result.Failure<string>(Error.Validation(
            "platform.notification_link_invalid", "The notification link is not allowed."));
    }

    /// <summary>
    /// Replaces registered <c>{{key}}</c> placeholders only. No expressions, no nested evaluation.
    /// HTML rendering encodes every substitution.
    /// </summary>
    public static string Render(
        string template,
        IReadOnlyDictionary<string, object?> parameters,
        bool html)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(parameters);

        return PlaceholderPattern().Replace(template, match =>
        {
            var key = match.Groups[1].Value;
            if (!parameters.TryGetValue(key, out var value) || value is null)
            {
                return string.Empty;
            }

            var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            return html ? WebUtility.HtmlEncode(text) : text;
        });
    }

    public static IReadOnlyList<string> MissingParameters(
        IEnumerable<string> required,
        IReadOnlyDictionary<string, object?> parameters) =>
        required.Where(key => !parameters.ContainsKey(key) || parameters[key] is null).ToArray();

    public static string DigestKey(Guid userId, DateOnly localDate) =>
        string.Create(CultureInfo.InvariantCulture, $"digest:{userId:N}:{localDate:yyyy-MM-dd}");

    /// <summary>
    /// Mandatory categories stay immediate (PLT-209 §14.3, decision D4). A digest must never delay an
    /// approval or a security notice.
    /// </summary>
    public static readonly string[] DigestExcludedCategories = ["approval", "security"];

    /// <summary>
    /// True when one notification belongs in the daily digest: the recipient chose the daily mode for
    /// its category, the category is not mandatory, and the item is not urgent.
    /// </summary>
    public static bool DigestEligible(string? category, string? priority, string? digestMode) =>
        string.Equals(digestMode, "daily", StringComparison.OrdinalIgnoreCase)
        && category is not null
        && !DigestExcludedCategories.Contains(category, StringComparer.OrdinalIgnoreCase)
        && !string.Equals(priority, "high", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(priority, "urgent", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Stable intent id for one user and one local day, so the database uniqueness on
    /// (tenant, intent, recipient) makes a second digest that day impossible even from a second worker.
    /// </summary>
    public static Guid DigestIntentId(Guid userId, DateOnly localDate)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(DigestKey(userId, localDate)));
        return new Guid(bytes.AsSpan(0, 16));
    }

    public static bool DedupeApplies(DateTimeOffset createdAtUtc, DateTimeOffset nowUtc, bool isRead) =>
        !isRead && nowUtc - createdAtUtc <= DedupeWindow;

    private static TimeZoneInfo ResolveZone(string? timeZoneId)
    {
        try
        {
            return string.IsNullOrWhiteSpace(timeZoneId)
                ? TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo")
                : TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
        }
    }

    public const int MaxTemplateSubjectLength = 200;
    public const int MaxTemplateBodyLength = 4000;

    /// <summary>
    /// Extracts valid <c>{{param}}</c> placeholder names from a template fragment.
    /// </summary>
    public static IReadOnlyList<string> ExtractPlaceholders(string template)
    {
        if (string.IsNullOrEmpty(template))
        {
            return [];
        }

        return PlaceholderPattern()
            .Matches(template)
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// Validates template subject/body lengths, balanced <c>{{param}}</c> syntax, and (when provided)
    /// that every placeholder belongs to the template's allowed parameter set.
    /// </summary>
    public static Result ValidateTemplateContent(
        string? subject,
        string body,
        IReadOnlyCollection<string>? allowedPlaceholders = null)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return Result.Failure(Error.Validation(
                "platform.notification_template_invalid",
                "Template body is required."));
        }

        if (subject is not null && subject.Length > MaxTemplateSubjectLength)
        {
            return Result.Failure(Error.Validation(
                "platform.notification_template_invalid",
                $"Template subject must not exceed {MaxTemplateSubjectLength} characters."));
        }

        if (body.Length > MaxTemplateBodyLength)
        {
            return Result.Failure(Error.Validation(
                "platform.notification_template_invalid",
                $"Template body must not exceed {MaxTemplateBodyLength} characters."));
        }

        var combined = $"{subject ?? string.Empty}\n{body}";
        var stripped = PlaceholderPattern().Replace(combined, string.Empty);
        if (stripped.Contains("{{", StringComparison.Ordinal) ||
            stripped.Contains("}}", StringComparison.Ordinal))
        {
            return Result.Failure(Error.Validation(
                "platform.notification_template_invalid",
                "Template contains malformed placeholders."));
        }

        if (allowedPlaceholders is not null)
        {
            var allowed = new HashSet<string>(allowedPlaceholders, StringComparer.Ordinal);
            var unknown = ExtractPlaceholders(combined)
                .Where(name => !allowed.Contains(name))
                .ToArray();
            if (unknown.Length > 0)
            {
                return Result.Failure(Error.Validation(
                    "platform.notification_template_invalid",
                    $"Template contains unknown placeholders: {string.Join(", ", unknown)}."));
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// Validates allowed template lifecycle transitions:
    /// draft -> draft | active | retired;
    /// active -> active | draft | retired;
    /// retired -> retired | draft (cannot reactivate a retired version directly without draft review).
    /// </summary>
    public static bool IsValidTemplateTransition(string currentStatus, string nextStatus) =>
        (currentStatus, nextStatus) switch
        {
            ("draft", "draft" or "active" or "retired") => true,
            ("active", "active" or "draft" or "retired") => true,
            ("retired", "retired" or "draft") => true,
            _ => false
        };

    [GeneratedRegex(@"\{\{([A-Za-z0-9_]+)\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderPattern();
}
