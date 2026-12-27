using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Construction.Platform.Api.RateLimiting;

/// <summary>
/// HMAC-SHA256 partition key generation for PLT-233 account counters.
/// Raw email addresses and raw account identifiers never leave this class as partition keys.
/// </summary>
public sealed class PlatformAuthPartitionKeyer
{
    private readonly byte[] _key;

    public PlatformAuthPartitionKeyer(IOptions<PlatformAuthRateLimitingOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var secret = options.Value.HmacSecret;
        if (string.IsNullOrWhiteSpace(secret)
            || Encoding.UTF8.GetByteCount(secret) < PlatformAuthRateLimitingOptions.HmacSecretMinBytes)
        {
            throw new InvalidOperationException(
                $"Platform:AuthRateLimiting:HmacSecret is required and must be at least {PlatformAuthRateLimitingOptions.HmacSecretMinBytes} bytes.");
        }

        _key = Encoding.UTF8.GetBytes(secret);
    }

    public string CreateTenantLoginAccountKey(string normalizedEmail) =>
        Compute("tenant-login\0" + normalizedEmail);

    public string CreateOperatorLoginAccountKey(string normalizedEmail) =>
        Compute("operator-login\0" + normalizedEmail);

    public string CreateTenantRefreshAccountKey(Guid tenantId, Guid userId) =>
        Compute(
            "tenant-refresh-account\0"
            + tenantId.ToString("D", CultureInfo.InvariantCulture)
            + ":"
            + userId.ToString("D", CultureInfo.InvariantCulture));

    private string Compute(string value)
    {
        var mac = HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(mac).ToLowerInvariant();
    }
}

/// <summary>
/// Normalizes login emails exactly like the existing login flow (<c>Trim()</c> + lower invariant)
/// and refuses missing, malformed, or overlong values so they never create an account partition.
/// </summary>
public static class AccountEmailNormalizer
{
    public static bool TryNormalize(string? raw, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length > PlatformAuthRateLimitingOptions.MaxEmailLength)
        {
            return false;
        }

        normalized = trimmed.ToLowerInvariant();
        return IsValidEmail(normalized);
    }

    private static bool IsValidEmail(string email)
    {
        foreach (var ch in email)
        {
            if (char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                return false;
            }
        }

        var atIndex = email.IndexOf('@', StringComparison.Ordinal);
        if (atIndex <= 0
            || atIndex != email.LastIndexOf('@')
            || atIndex == email.Length - 1)
        {
            return false;
        }

        var local = email[..atIndex];
        var domain = email[(atIndex + 1)..];
        if (local.Length > 64 || domain.Length > 253)
        {
            return false;
        }

        if (!domain.Contains('.')
            || domain.StartsWith('.')
            || domain.EndsWith('.'))
        {
            return false;
        }

        foreach (var label in domain.Split('.'))
        {
            if (label.Length == 0)
            {
                return false;
            }
        }

        return true;
    }
}
