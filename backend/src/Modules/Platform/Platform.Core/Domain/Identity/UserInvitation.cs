using System.Security.Cryptography;
using System.Text;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;

namespace Construction.Platform.Core.Domain.Identity;

/// <summary>
/// Persisted invitation record in <c>platform.user_invitations</c> (Spec 01 §4.2, §6.1 BR-PLT-08, PLT-111).
/// Stores only the SHA-256 hash of the 32-byte CSPRNG token; raw tokens are never persisted or logged.
/// </summary>
public sealed class UserInvitation : ITenantScopedEntity
{
    public const string EmailChannel = "email";
    public static readonly TimeSpan DefaultTtl = TimeSpan.FromDays(7);

    private UserInvitation() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = default!;
    public string Channel { get; private set; } = EmailChannel;
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public int SentCount { get; private set; } = 1;
    public DateTimeOffset? DeliveredAt { get; private set; }
    public string? ProviderMessageId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static UserInvitation Create(
        Guid id,
        TenantId tenantId,
        Guid userId,
        string tokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        int sentCount = 1)
    {
        if (id == Guid.Empty || userId == Guid.Empty)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Invitation and user identifiers are required.");
        }

        tenantId.EnsureValid();

        if (string.IsNullOrWhiteSpace(tokenHash))
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Invitation token hash is required.");
        }

        if (expiresAt <= createdAt)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Invitation expiry must be after creation time.");
        }

        if (sentCount < 1)
        {
            throw new DomainRuleViolation(PlatformErrorCodes.ValidationFailed, "Invitation sent count must be >= 1.");
        }

        return new UserInvitation
        {
            Id = id,
            TenantId = tenantId,
            UserId = userId,
            TokenHash = tokenHash.Trim().ToLowerInvariant(),
            Channel = EmailChannel,
            ExpiresAt = expiresAt,
            SentCount = sentCount,
            CreatedAt = createdAt
        };
    }

    public bool IsUsable(DateTimeOffset now) =>
        AcceptedAt is null && RevokedAt is null && ExpiresAt > now;

    public bool IsDeliveredAndValid(DateTimeOffset now) =>
        DeliveredAt.HasValue && IsUsable(now);

    public void MarkDelivered(DateTimeOffset deliveredAt, string? providerMessageId)
    {
        DeliveredAt = deliveredAt;
        ProviderMessageId = string.IsNullOrWhiteSpace(providerMessageId) ? null : providerMessageId.Trim();
    }

    public void MarkAccepted(DateTimeOffset acceptedAt)
    {
        if (!IsUsable(acceptedAt))
        {
            throw new DomainRuleViolation(PlatformErrorCodes.TokenInvalid, PlatformErrorCodes.English(PlatformErrorCodes.TokenInvalid));
        }

        AcceptedAt = acceptedAt;
    }

    public void Revoke(DateTimeOffset revokedAt)
    {
        if (AcceptedAt is null && RevokedAt is null)
        {
            RevokedAt = revokedAt;
        }
    }

    /// <summary>Generates a cryptographically secure 32-byte URL-safe base64url token.</summary>
    public static string GenerateRawToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    /// <summary>Computes lowercase hex SHA-256 hash of a raw invitation token.</summary>
    public static string HashToken(string rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return string.Empty;
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken.Trim()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
