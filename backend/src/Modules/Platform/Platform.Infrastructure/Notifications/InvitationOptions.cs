namespace Construction.Platform.Infrastructure.Notifications;

/// <summary>
/// Configuration for tenant-admin invitation links and expiry (Spec 01 §6.1 BR-PLT-08, PLT-111).
/// Uses a URL fragment (<c>#token=...</c>) so the raw token is never transmitted to HTTP servers or access logs.
/// </summary>
public sealed class InvitationOptions
{
    public const string SectionName = "Platform:Invitations";

    public string FrontendBaseUrl { get; set; } = "http://localhost:3000";
    public int ExpiryDays { get; set; } = 7;

    public string BuildAcceptUrl(string locale, string rawToken)
    {
        var normalizedBase = (FrontendBaseUrl ?? "http://localhost:3000").Trim().TrimEnd('/');
        var normalizedLocale = string.Equals(locale?.Trim(), "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";
        return $"{normalizedBase}/{normalizedLocale}/accept-invitation#token={Uri.EscapeDataString(rawToken)}";
    }
}
