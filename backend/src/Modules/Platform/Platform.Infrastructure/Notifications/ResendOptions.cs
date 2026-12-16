namespace Construction.Platform.Infrastructure.Notifications;

/// <summary>
/// Configuration for Resend transactional email delivery (PLT-111).
/// All values must be supplied via environment variables (<c>Notifications__Resend__*</c>) or a secret store.
/// Never commit API keys, and never use the <c>@resend.dev</c> test sender outside Development.
/// </summary>
public sealed class ResendOptions
{
    public const string SectionName = "Notifications:Resend";

    public string ApiKey { get; set; } = string.Empty;
    public string ApiBaseUrl { get; set; } = "https://api.resend.com";
    public string SenderEmail { get; set; } = string.Empty;
    public string SenderName { get; set; } = "Bonyan";
    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>
    /// Returns true if <see cref="SenderEmail"/> uses Resend's development-only <c>@resend.dev</c> domain.
    /// </summary>
    public static bool IsTestSender(string? senderEmail) =>
        !string.IsNullOrWhiteSpace(senderEmail)
        && senderEmail.Trim().EndsWith("@resend.dev", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Formats the RFC 5322 <c>from</c> header value expected by Resend (<c>Name &lt;email&gt;</c> or bare email).
    /// </summary>
    public string FormatFromAddress()
    {
        var email = SenderEmail.Trim();
        var name = SenderName?.Trim();
        return string.IsNullOrWhiteSpace(name) ? email : $"{name} <{email}>";
    }
}
