using Construction.Platform.Api.RateLimiting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Construction.Api.Tests.RateLimiting;

public sealed class PlatformAuthPartitionKeyerTests
{
    private const string SecretA = "0123456789abcdef0123456789abcdef";
    private const string SecretB = "abcdef0123456789abcdef0123456789";

    [Fact]
    public void TenantLoginKey_IsDeterministic_AndDoesNotContainRawEmail()
    {
        var keyer = new PlatformAuthPartitionKeyer(Options.Create(new PlatformAuthRateLimitingOptions
        {
            HmacSecret = SecretA
        }));

        var first = keyer.CreateTenantLoginAccountKey("user@example.com");
        var second = keyer.CreateTenantLoginAccountKey("user@example.com");
        var other = keyer.CreateTenantLoginAccountKey("other@example.com");

        Assert.Equal(first, second);
        Assert.NotEqual(first, other);
        Assert.DoesNotContain("user", first, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("example", first, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(64, first.Length);
    }

    [Fact]
    public void TenantAndOperatorLoginKeys_AreIsolatedForSameEmail()
    {
        var keyer = CreateKeyer(SecretA);

        var tenant = keyer.CreateTenantLoginAccountKey("same@example.com");
        var operatorKey = keyer.CreateOperatorLoginAccountKey("same@example.com");

        Assert.NotEqual(tenant, operatorKey);
    }

    [Fact]
    public void DifferentSecrets_ProduceDifferentKeys()
    {
        var tenantA = CreateKeyer(SecretA).CreateTenantLoginAccountKey("user@example.com");
        var tenantB = CreateKeyer(SecretB).CreateTenantLoginAccountKey("user@example.com");

        Assert.NotEqual(tenantA, tenantB);
    }

    [Fact]
    public void RefreshAccountKey_UsesTenantAndUser_AndIsDeterministic()
    {
        var keyer = CreateKeyer(SecretA);
        var tenantId = Guid.Parse("11111111-1111-7111-8111-111111111111");
        var userId = Guid.Parse("22222222-2222-7222-8222-222222222222");

        var first = keyer.CreateTenantRefreshAccountKey(tenantId, userId);
        var second = keyer.CreateTenantRefreshAccountKey(tenantId, userId);
        var otherUser = keyer.CreateTenantRefreshAccountKey(tenantId, Guid.NewGuid());
        var otherTenant = keyer.CreateTenantRefreshAccountKey(Guid.NewGuid(), userId);

        Assert.Equal(first, second);
        Assert.NotEqual(first, otherUser);
        Assert.NotEqual(first, otherTenant);
    }

    [Theory]
    [InlineData(" User@Example.COM ", "user@example.com")]
    [InlineData("USER@sub.example.com", "user@sub.example.com")]
    public void Normalizer_TrimsAndLowercases(string raw, string expected)
    {
        Assert.True(AccountEmailNormalizer.TryNormalize(raw, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("missing-at.example.com")]
    [InlineData("a@@example.com")]
    [InlineData("a@example")]
    [InlineData("a b@example.com")]
    [InlineData("a@example..com")]
    public void Normalizer_RejectsMissingOrMalformed(string? raw)
    {
        Assert.False(AccountEmailNormalizer.TryNormalize(raw, out _));
    }

    [Fact]
    public void Normalizer_RejectsOverlongEmail()
    {
        var raw = new string('a', 250) + "@x.com";
        Assert.True(raw.Length > PlatformAuthRateLimitingOptions.MaxEmailLength);
        Assert.False(AccountEmailNormalizer.TryNormalize(raw, out _));
    }

    private static PlatformAuthPartitionKeyer CreateKeyer(string secret) =>
        new(Options.Create(new PlatformAuthRateLimitingOptions { HmacSecret = secret }));
}
