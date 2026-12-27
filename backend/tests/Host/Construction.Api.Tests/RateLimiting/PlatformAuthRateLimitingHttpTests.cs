using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Platform.Api;
using Construction.Platform.Api.RateLimiting;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Application.Operators;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Construction.Api.Tests.RateLimiting;

public sealed class PlatformAuthRateLimitingHttpTests
{
    private const string SimulatedIpHeader = "X-Test-Client-IP";

    [Fact]
    public async Task TenantLogin_IpLimit_Returns429ProblemDetailsWithRetryAfter_AndCountsMalformedJson()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        for (var i = 0; i < PlatformAuthRateLimitingOptions.TenantLoginIpPermitLimit; i++)
        {
            using var response = await SendRawLoginAsync(client, "{not-json", "203.0.113.1");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var rejected = await SendRawLoginAsync(client, "{not-json", "203.0.113.1");
        await AssertRateLimitProblemAsync(rejected);
    }

    [Fact]
    public async Task TenantLogin_MalformedMissingInvalidOverlongEmail_DoNotCreateAccountPartition()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        for (var i = 0; i < 11; i++)
        {
            using var missing = await PostJsonAsync(client, "/api/v1/platform/auth/login", new { password = "x" }, "203.0.113.2");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, missing.StatusCode);
        }

        for (var i = 0; i < 11; i++)
        {
            using var invalid = await PostJsonAsync(client, "/api/v1/platform/auth/login", new { email = "not-an-email", password = "x" }, "203.0.113.2");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, invalid.StatusCode);
        }

        using var valid = await PostJsonAsync(client, "/api/v1/platform/auth/login", new { email = "valid@example.com", password = "x" }, "203.0.113.2");
        Assert.NotEqual(HttpStatusCode.TooManyRequests, valid.StatusCode);

        var overlong = new string('a', 250) + "@x.com";
        for (var i = 0; i < 11; i++)
        {
            using var response = await PostJsonAsync(client, "/api/v1/platform/auth/login", new { email = overlong, password = "x" }, "203.0.113.3");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var afterOverlong = await PostJsonAsync(client, "/api/v1/platform/auth/login", new { email = "valid2@example.com", password = "x" }, "203.0.113.3");
        Assert.NotEqual(HttpStatusCode.TooManyRequests, afterOverlong.StatusCode);
    }

    [Fact]
    public async Task TenantLogin_AccountLimit_NormalizesEmail_AndCountsSuccessAndFailure()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var variants = new[]
        {
            "User@Example.com",
            " user@example.com ",
            "USER@example.COM",
            "uSeR@ExAmPlE.cOm"
        };

        var sawSuccess = false;
        var sawFailure = false;
        for (var i = 0; i < PlatformAuthRateLimitingOptions.TenantLoginAccountPermitLimit; i++)
        {
            var password = i % 2 == 0 ? "good" : "bad";
            using var response = await PostJsonAsync(
                client,
                "/api/v1/platform/auth/login",
                new { email = variants[i % variants.Length], password },
                "203.0.113.4");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
            sawSuccess |= response.StatusCode == HttpStatusCode.OK;
            sawFailure |= response.StatusCode == HttpStatusCode.Unauthorized;
        }

        Assert.True(sawSuccess);
        Assert.True(sawFailure);

        using var rejected = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/login",
            new { email = "USER@EXAMPLE.COM", password = "good" },
            "203.0.113.4");
        await AssertRateLimitProblemAsync(rejected);
    }

    [Fact]
    public async Task TenantLogin_DifferentEmailsShareIpCounter_AndAccountRejectDoesNotBlockAnotherAccount()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        // Account limit for one email does not block another email on the same IP.
        for (var i = 0; i < PlatformAuthRateLimitingOptions.TenantLoginAccountPermitLimit; i++)
        {
            using var response = await PostJsonAsync(
                client,
                "/api/v1/platform/auth/login",
                new { email = "blocked@example.com", password = "bad" },
                "203.0.113.5");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using (var blocked = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/login",
            new { email = "blocked@example.com", password = "bad" },
            "203.0.113.5"))
        {
            await AssertRateLimitProblemAsync(blocked);
        }

        using (var other = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/login",
            new { email = "other@example.com", password = "bad" },
            "203.0.113.5"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, other.StatusCode);
        }

        // Different emails share the IP counter.
        for (var i = 0; i < PlatformAuthRateLimitingOptions.TenantLoginIpPermitLimit; i++)
        {
            using var response = await PostJsonAsync(
                client,
                "/api/v1/platform/auth/login",
                new { email = $"user-{i}@example.com", password = "bad" },
                "203.0.113.6");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var ipRejected = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/login",
            new { email = "last@example.com", password = "bad" },
            "203.0.113.6");
        await AssertRateLimitProblemAsync(ipRejected);
    }

    [Fact]
    public async Task OperatorLogin_HasSeparateIpAndAccountLimits_AndIsolatedNamespace()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        // Exhaust tenant login account bucket for the shared email.
        for (var i = 0; i < PlatformAuthRateLimitingOptions.TenantLoginAccountPermitLimit; i++)
        {
            using var tenant = await PostJsonAsync(
                client,
                "/api/v1/platform/auth/login",
                new { email = "shared@example.com", password = "bad" },
                "203.0.113.7");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, tenant.StatusCode);
        }

        // Operator namespace starts fresh and allows 5 attempts.
        for (var i = 0; i < PlatformAuthRateLimitingOptions.OperatorLoginAccountPermitLimit; i++)
        {
            using var op = await PostJsonAsync(
                client,
                "/operator/v1/auth/login",
                new { email = i % 2 == 0 ? "shared@example.com" : " SHARED@EXAMPLE.COM ", password = "bad", totpCode = "000000" },
                "203.0.113.7");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, op.StatusCode);
        }

        using var rejected = await PostJsonAsync(
            client,
            "/operator/v1/auth/login",
            new { email = "shared@example.com", password = "bad", totpCode = "000000" },
            "203.0.113.7");
        await AssertRateLimitProblemAsync(rejected);

        // Operator IP limit is 20 and separate from tenant login.
        for (var i = 0; i < PlatformAuthRateLimitingOptions.OperatorLoginIpPermitLimit; i++)
        {
            using var op = await SendRawOperatorLoginAsync(client, "{not-json", "203.0.113.8");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, op.StatusCode);
        }

        using var ipRejected = await SendRawOperatorLoginAsync(client, "{not-json", "203.0.113.8");
        await AssertRateLimitProblemAsync(ipRejected);

        using var tenantStillAllowed = await SendRawLoginAsync(client, "{not-json", "203.0.113.8");
        Assert.NotEqual(HttpStatusCode.TooManyRequests, tenantStillAllowed.StatusCode);
    }

    [Fact]
    public async Task TenantRefresh_IpLimitRunsBeforeOwnerLookup()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var tokens = Enumerable.Range(0, PlatformAuthRateLimitingOptions.TenantRefreshIpPermitLimit + 1)
            .Select(i => $"token-{i}")
            .ToArray();
        var owners = tokens
            .Take(PlatformAuthRateLimitingOptions.TenantRefreshIpPermitLimit)
            .Select((token, i) => new KeyValuePair<string, RefreshTokenOwner>(
                HashToken(token),
                new RefreshTokenOwner(Guid.NewGuid(), Guid.NewGuid())))
            .ToDictionary();
        factory.OwnerLookup.Resolver = hash => owners.GetValueOrDefault(hash);

        for (var i = 0; i < PlatformAuthRateLimitingOptions.TenantRefreshIpPermitLimit; i++)
        {
            using var response = await PostJsonAsync(
                client,
                "/api/v1/platform/auth/refresh",
                new { refreshToken = tokens[i] },
                "203.0.113.9");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        var lookupCountBeforeRejected = factory.OwnerLookup.SeenHashes.Count;
        using var rejected = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/refresh",
            new { refreshToken = tokens[^1] },
            "203.0.113.9");

        await AssertRateLimitProblemAsync(rejected);
        Assert.Equal(PlatformAuthRateLimitingOptions.TenantRefreshIpPermitLimit, lookupCountBeforeRejected);
        Assert.DoesNotContain(HashToken(tokens[^1]), factory.OwnerLookup.SeenHashes);
    }

    [Fact]
    public async Task TenantRefresh_KnownTokensForSameAccount_ShareAccountCounter()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var owner = new RefreshTokenOwner(Guid.NewGuid(), Guid.NewGuid());
        factory.OwnerLookup.Resolver = _ => owner;

        for (var i = 0; i < PlatformAuthRateLimitingOptions.TenantRefreshAccountPermitLimit; i++)
        {
            using var response = await PostJsonAsync(
                client,
                "/api/v1/platform/auth/refresh",
                new { refreshToken = $"session-token-{i}" },
                "203.0.113.10");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var rejected = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/refresh",
            new { refreshToken = "different-session-token" },
            "203.0.113.10");
        await AssertRateLimitProblemAsync(rejected);
    }

    [Fact]
    public async Task TenantRefresh_UnknownTokensUseOneSharedBucket_AndDoNotBlockKnownAccounts()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var knownHash = HashToken("known-token");
        factory.OwnerLookup.Resolver = hash => hash == knownHash
            ? new RefreshTokenOwner(Guid.NewGuid(), Guid.NewGuid())
            : null;

        for (var i = 0; i < 20; i++)
        {
            using var response = await PostJsonAsync(
                client,
                "/api/v1/platform/auth/refresh",
                new { refreshToken = $"random-unknown-{i}" },
                "203.0.113.11");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using (var rejected = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/refresh",
            new { refreshToken = "another-random-unknown" },
            "203.0.113.11"))
        {
            await AssertRateLimitProblemAsync(rejected);
        }

        using var known = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/refresh",
            new { refreshToken = "known-token" },
            "203.0.113.11");
        Assert.NotEqual(HttpStatusCode.TooManyRequests, known.StatusCode);
    }

    [Fact]
    public async Task TenantRefresh_LookupFailureIsNotChargedToInvalidTokenBucket()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        factory.OwnerLookup.Exception = new InvalidOperationException("database unavailable");

        using (var failed = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/refresh",
            new { refreshToken = "token-during-db-failure" },
            "203.0.113.12"))
        {
            Assert.NotEqual(HttpStatusCode.TooManyRequests, failed.StatusCode);
            Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        }

        factory.OwnerLookup.Exception = null;
        factory.OwnerLookup.Resolver = _ => null;

        for (var i = 0; i < 20; i++)
        {
            using var response = await PostJsonAsync(
                client,
                "/api/v1/platform/auth/refresh",
                new { refreshToken = $"unknown-{i}" },
                "203.0.113.12");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var rejected = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/refresh",
            new { refreshToken = "unknown-final" },
            "203.0.113.12");
        await AssertRateLimitProblemAsync(rejected);
    }

    [Fact]
    public async Task ForwardedHeaders_TrustedProxyIPIsUsed_AndUntrustedSpoofIsIgnored()
    {
        await using var factory = CreateFactory(useTrustedProxy: true);
        using var client = factory.CreateClient();

        for (var i = 0; i < PlatformAuthRateLimitingOptions.TenantLoginIpPermitLimit; i++)
        {
            using var response = await SendForwardedLoginAsync(client, "10.0.0.1", "203.0.113.50");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using (var rejected = await SendForwardedLoginAsync(client, "10.0.0.1", "203.0.113.50"))
        {
            await AssertRateLimitProblemAsync(rejected);
        }

        using (var untrustedSpoof = await SendForwardedLoginAsync(client, "10.0.0.2", "203.0.113.50"))
        {
            Assert.NotEqual(HttpStatusCode.TooManyRequests, untrustedSpoof.StatusCode);
        }

        using (var otherClientIp = await SendForwardedLoginAsync(client, "10.0.0.1", "203.0.113.51"))
        {
            Assert.NotEqual(HttpStatusCode.TooManyRequests, otherClientIp.StatusCode);
        }
    }

    [Theory]
    [InlineData("{\"email\":\"first@example.com\",\"email\":\"second@example.com\",\"password\":\"good\"}")]
    [InlineData("{\"email\":\"first@example.com\",\"Email\":\"second@example.com\",\"password\":\"good\"}")]
    [InlineData("{\"Email\":\"first@example.com\",\"EMAIL\":\"second@example.com\",\"password\":\"good\"}")]
    public async Task TenantLogin_DuplicateEmailProperties_AreRejected(string rawBody)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var response = await SendRawLoginAsync(client, rawBody, "203.0.113.20");

        await AssertAmbiguousRequestAsync(response);
    }

    [Theory]
    [InlineData("{\"refreshToken\":\"token-a\",\"refreshToken\":\"token-b\"}")]
    [InlineData("{\"refreshToken\":\"token-a\",\"RefreshToken\":\"token-b\"}")]
    [InlineData("{\"RefreshToken\":\"token-a\",\"REFRESHTOKEN\":\"token-b\"}")]
    public async Task TenantRefresh_DuplicateRefreshTokenProperties_AreRejected(string rawBody)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var response = await SendRawJsonAsync(
            client,
            "/api/v1/platform/auth/refresh",
            rawBody,
            "203.0.113.21");

        await AssertAmbiguousRequestAsync(response);
        Assert.Empty(factory.OwnerLookup.SeenHashes);
    }

    [Fact]
    public async Task OperatorLogin_DuplicateEmailProperties_AreRejected()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var raw = await SendRawJsonAsync(
            client,
            "/operator/v1/auth/login",
            "{\"email\":\"first@example.com\",\"Email\":\"second@example.com\",\"password\":\"bad\",\"totpCode\":\"000000\"}",
            "203.0.113.22");

        await AssertAmbiguousRequestAsync(raw);
    }

    [Fact]
    public async Task DuplicateEmail_CountsAgainstIpLimit_AndConsumesNoAccountPartition()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        // 25 ambiguous requests that name an attacker account first and a victim account second.
        // IP limit is 30, so none may be rejected for rate limiting yet.
        for (var i = 0; i < 25; i++)
        {
            using var ambiguous = await SendRawLoginAsync(
                client,
                "{\"email\":\"attacker@example.com\",\"email\":\"victim@example.com\",\"password\":\"good\"}",
                "203.0.113.23");
            await AssertAmbiguousRequestAsync(ambiguous);
        }

        // Neither the first account nor the second account consumed its account partition.
        for (var i = 0; i < PlatformAuthRateLimitingOptions.TenantLoginAccountPermitLimit; i++)
        {
            using var attacker = await PostJsonAsync(
                client,
                "/api/v1/platform/auth/login",
                new { email = "attacker@example.com", password = "bad" },
                "203.0.113.24");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, attacker.StatusCode);
        }

        for (var i = 0; i < PlatformAuthRateLimitingOptions.TenantLoginAccountPermitLimit; i++)
        {
            using var victim = await PostJsonAsync(
                client,
                "/api/v1/platform/auth/login",
                new { email = "victim@example.com", password = "bad" },
                "203.0.113.25");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, victim.StatusCode);
        }

        // The normal victim account limit still triggers on the 11th request.
        using var victimRejected = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/login",
            new { email = "victim@example.com", password = "bad" },
            "203.0.113.25");
        await AssertRateLimitProblemAsync(victimRejected);

        // Ambiguous requests consumed the IP attempts: request 31 on the same IP is rejected.
        for (var i = 0; i < 5; i++)
        {
            using var remaining = await SendRawLoginAsync(
                client,
                "{\"email\":\"a@example.com\",\"email\":\"b@example.com\",\"password\":\"good\"}",
                "203.0.113.23");
            await AssertAmbiguousRequestAsync(remaining);
        }

        using var ipRejected = await SendRawLoginAsync(
            client,
            "{\"email\":\"a@example.com\",\"email\":\"b@example.com\",\"password\":\"good\"}",
            "203.0.113.23");
        await AssertRateLimitProblemAsync(ipRejected);
    }

    [Fact]
    public async Task DuplicateRefreshToken_CountsAgainstIpLimit_AndConsumesNoAccountOrLookup()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var knownHash = HashToken("known-token");
        var owner = new RefreshTokenOwner(Guid.NewGuid(), Guid.NewGuid());
        factory.OwnerLookup.Resolver = hash => hash == knownHash
            ? owner
            : null;

        for (var i = 0; i < PlatformAuthRateLimitingOptions.TenantRefreshIpPermitLimit; i++)
        {
            using var ambiguous = await SendRawJsonAsync(
                client,
                "/api/v1/platform/auth/refresh",
                "{\"refreshToken\":\"known-token\",\"refreshToken\":\"token-b\"}",
                "203.0.113.26");
            await AssertAmbiguousRequestAsync(ambiguous);
        }

        using var ipRejected = await SendRawJsonAsync(
            client,
            "/api/v1/platform/auth/refresh",
            "{\"refreshToken\":\"known-token\",\"refreshToken\":\"token-b\"}",
            "203.0.113.26");
        await AssertRateLimitProblemAsync(ipRejected);
        Assert.Empty(factory.OwnerLookup.SeenHashes);

        // The known token's account partition is still untouched: 20 normal requests pass.
        for (var i = 0; i < PlatformAuthRateLimitingOptions.TenantRefreshAccountPermitLimit; i++)
        {
            using var normal = await PostJsonAsync(
                client,
                "/api/v1/platform/auth/refresh",
                new { refreshToken = "known-token" },
                "203.0.113.27");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, normal.StatusCode);
        }

        using var accountRejected = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/refresh",
            new { refreshToken = "known-token" },
            "203.0.113.27");
        await AssertRateLimitProblemAsync(accountRejected);
    }

    [Fact]
    public async Task NormalLoginWithoutDuplicateProperties_StillAuthenticates()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var success = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/login",
            new { email = "normal@example.com", password = "good" },
            "203.0.113.28");
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);

        using var failure = await PostJsonAsync(
            client,
            "/api/v1/platform/auth/login",
            new { email = "normal@example.com", password = "bad" },
            "203.0.113.28");
        Assert.Equal(HttpStatusCode.Unauthorized, failure.StatusCode);
    }

    [Theory]
    [InlineData("0.0.0.0/0")]
    [InlineData("::/0")]
    public async Task ProductionStartup_FailsWhenTrustedNetworkIsUnrestricted(string network)
    {
        var configValues = new Dictionary<string, string?>
        {
            ["Platform:AuthRateLimiting:HmacSecret"] = new string('a', 32),
            ["Platform:AuthRateLimiting:TrustedProxies:Networks:0"] = network,
            ["Platform:AuthRateLimiting:TrustedProxies:ForwardLimit"] = "1"
        };
        using var host = new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.UseEnvironment("Production");
                web.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(configValues));
                web.ConfigureServices((context, services) =>
                {
                    services.AddLogging();
                    services.AddPlatformApi(context.Configuration);
                });
            })
            .Build();

        var exception = await Assert.ThrowsAsync<Microsoft.Extensions.Options.OptionsValidationException>(
            () => host.StartAsync());
        Assert.Contains(network, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Production_WithoutReliableClientIp_Returns503()
    {
        var configValues = new Dictionary<string, string?>
        {
            ["Platform:AuthRateLimiting:HmacSecret"] = new string('a', 32),
            ["Platform:AuthRateLimiting:TrustedProxies:Proxies:0"] = "10.0.0.1",
            ["Platform:AuthRateLimiting:TrustedProxies:ForwardLimit"] = "1"
        };
        using var host = await new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.UseEnvironment("Production");
                web.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(configValues));
                web.ConfigureServices((context, services) =>
                {
                    services.AddLogging();
                    services.AddRouting();
                    services.AddPlatformApi(context.Configuration);
                    services.AddSingleton<IRefreshTokenOwnerLookup>(new StubRefreshTokenOwnerLookup());
                    services.AddSingleton<ITokenService>(new StubTokenService());
                });
                web.Configure(app =>
                {
                    app.UsePlatformTrustedForwardedHeaders();
                    app.UsePlatformAuthRateLimiting();
                    app.UseRouting();
                    app.UseEndpoints(endpoints =>
                    {
                        endpoints.MapPost("/api/v1/platform/auth/login", () => Results.Ok());
                    });
                });
            })
            .StartAsync();

        using var client = host.GetTestClient();
        using var response = await client.PostAsJsonAsync(
            "/api/v1/platform/auth/login",
            new { email = "user@example.com", password = "x" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("client_ip_unavailable", body.GetProperty("code").GetString());
        Assert.Equal(503, body.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task ProductionStartup_FailsWhenTrustedProxiesAreMissing()
    {
        var configValues = new Dictionary<string, string?>
        {
            ["Platform:AuthRateLimiting:HmacSecret"] = new string('a', 32),
            ["Platform:AuthRateLimiting:TrustedProxies:ForwardLimit"] = "1"
        };
        using var host = new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.UseEnvironment("Production");
                web.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(configValues));
                web.ConfigureServices((context, services) =>
                {
                    services.AddLogging();
                    services.AddPlatformApi(context.Configuration);
                });
            })
            .Build();

        await Assert.ThrowsAsync<Microsoft.Extensions.Options.OptionsValidationException>(
            () => host.StartAsync());
    }

    [Fact]
    public async Task ProductionStartup_FailsWhenTrustedProxyConfigurationIsInvalid()
    {
        var configValues = new Dictionary<string, string?>
        {
            ["Platform:AuthRateLimiting:HmacSecret"] = new string('a', 32),
            ["Platform:AuthRateLimiting:TrustedProxies:Networks:0"] = "not-a-cidr",
            ["Platform:AuthRateLimiting:TrustedProxies:ForwardLimit"] = "1"
        };
        using var host = new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.UseEnvironment("Production");
                web.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(configValues));
                web.ConfigureServices((context, services) =>
                {
                    services.AddLogging();
                    services.AddPlatformApi(context.Configuration);
                });
            })
            .Build();

        await Assert.ThrowsAsync<Microsoft.Extensions.Options.OptionsValidationException>(
            () => host.StartAsync());
    }

    private static TestApiFactory CreateFactory(bool useTrustedProxy = false)
    {
        var factory = new TestApiFactory(useTrustedProxy);
        return factory;
    }

    private static async Task<HttpResponseMessage> SendRawLoginAsync(
        HttpClient client,
        string rawBody,
        string clientIp) =>
        await SendRawJsonAsync(client, "/api/v1/platform/auth/login", rawBody, clientIp);

    private static async Task<HttpResponseMessage> SendRawJsonAsync(
        HttpClient client,
        string path,
        string rawBody,
        string clientIp)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent(rawBody, Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation(SimulatedIpHeader, clientIp);
        return await client.SendAsync(request);
    }

    private static async Task AssertAmbiguousRequestAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(400, body.GetProperty("status").GetInt32());
        Assert.Equal("invalid_request", body.GetProperty("code").GetString());
    }

    private static async Task<HttpResponseMessage> SendRawOperatorLoginAsync(
        HttpClient client,
        string rawBody,
        string clientIp)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/operator/v1/auth/login")
        {
            Content = new StringContent(rawBody, Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation(SimulatedIpHeader, clientIp);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendForwardedLoginAsync(
        HttpClient client,
        string remoteIp,
        string forwardedFor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/platform/auth/login")
        {
            Content = new StringContent("{not-json", Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("X-Test-Remote-Ip", remoteIp);
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", forwardedFor);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PostJsonAsync(
        HttpClient client,
        string path,
        object body,
        string clientIp)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.TryAddWithoutValidation(SimulatedIpHeader, clientIp);
        return await client.SendAsync(request);
    }

    private static async Task AssertRateLimitProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.TryGetValues("Retry-After", out var retryValues));
        Assert.True(int.TryParse(retryValues.Single(), out var seconds));
        Assert.InRange(seconds, 1, 900);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(429, body.GetProperty("status").GetInt32());
        Assert.Equal("rate_limit_exceeded", body.GetProperty("code").GetString());
        Assert.Equal("rate_limit_exceeded", body.GetProperty("title").GetString());
    }

    private static string HashToken(string rawToken)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private sealed class TestApiFactory : WebApplicationFactory<Program>
    {
        private readonly bool _useTrustedProxy;

        public TestApiFactory(bool useTrustedProxy)
        {
            _useTrustedProxy = useTrustedProxy;
        }

        public StubIdentityService IdentityService { get; } = new();

        public StubOperatorAuthService OperatorAuthService { get; } = new();

        public StubRefreshTokenOwnerLookup OwnerLookup { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var values = new Dictionary<string, string?>
                {
                    ["Platform:AuthRateLimiting:SimulatedClientIp:Enabled"] = _useTrustedProxy ? "false" : "true",
                    ["Platform:AuthRateLimiting:SimulatedClientIp:HeaderName"] = SimulatedIpHeader
                };
                if (_useTrustedProxy)
                {
                    values["Platform:AuthRateLimiting:TrustedProxies:Proxies:0"] = "10.0.0.1";
                    values["Platform:AuthRateLimiting:TrustedProxies:ForwardLimit"] = "1";
                }

                config.AddInMemoryCollection(values);
            });

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IIdentityService>();
                services.AddSingleton<IIdentityService>(IdentityService);
                services.RemoveAll<IOperatorAuthService>();
                services.AddSingleton<IOperatorAuthService>(OperatorAuthService);
                services.RemoveAll<IRefreshTokenOwnerLookup>();
                services.AddSingleton<IRefreshTokenOwnerLookup>(OwnerLookup);
                services.RemoveAll<DbContextOptions<PlatformDbContext>>();
                services.AddDbContext<PlatformDbContext>(options =>
                    options.UseInMemoryDatabase("plt233-" + Guid.NewGuid().ToString("N")));

                if (_useTrustedProxy)
                {
                    services.AddSingleton<IStartupFilter, RemoteIpStartupFilter>();
                }
            });
        }
    }

    private sealed class RemoteIpStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use(async (context, nextMiddleware) =>
                {
                    if (context.Request.Headers.TryGetValue("X-Test-Remote-Ip", out var raw)
                        && IPAddress.TryParse(raw.ToString(), out var address))
                    {
                        context.Connection.RemoteIpAddress = address;
                    }

                    await nextMiddleware();
                });
                next(app);
            };
    }

    private sealed class StubIdentityService : IIdentityService
    {
        public Task<Result<AuthTokenResponse>> LoginAsync(
            LoginRequest request,
            string? ip = null,
            string? userAgent = null,
            CancellationToken cancellationToken = default)
        {
            if (request.Password == "good")
            {
                return Task.FromResult(Result.Success(new AuthTokenResponse("access", "refresh", 900)));
            }

            return Task.FromResult(Result.Failure<AuthTokenResponse>(
                new Error("platform.invalid_credentials", "Invalid credentials.")));
        }

        public Task<Result<AuthTokenResponse>> RefreshTokenAsync(
            string rawRefreshToken,
            string? ip = null,
            string? userAgent = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<AuthTokenResponse>(
                new Error("platform.invalid_credentials", "Invalid refresh token.")));

        public Task<Result> LogoutAsync(
            UserId userId,
            Guid? familyId = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());

        public Task<Result> LogoutAsync(
            UserId userId,
            TenantId? tenantId,
            Guid? familyId = null,
            string? ip = null,
            string? userAgent = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());

        public Task<Result<UserProfileResponse>> GetCurrentUserProfileAsync(
            UserId userId,
            TenantId tenantId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<UserProfileResponse>(
                new Error("platform.user_not_found", "User profile not found.")));

        public Task<Result<AuthTokenResponse>> AcceptInvitationAsync(
            AcceptInvitationRequest request,
            string? ip = null,
            string? userAgent = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<AuthTokenResponse>(
                new Error("platform.token_invalid", "The invitation token is invalid.")));
    }

    private sealed class StubOperatorAuthService : IOperatorAuthService
    {
        public Task<Result<OperatorMfaEnrollResponse>> EnrollMfaAsync(
            OperatorMfaEnrollRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<OperatorMfaEnrollResponse>(
                Error.Unauthorized(PlatformErrorCodes.OperatorInvalidCredentials, "Invalid credentials.")));

        public Task<Result> ActivateMfaAsync(
            OperatorMfaActivateRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure(
                Error.Unauthorized(PlatformErrorCodes.OperatorInvalidCredentials, "Invalid credentials.")));

        public Task<Result<OperatorLoginResponse>> LoginAsync(
            OperatorLoginRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<OperatorLoginResponse>(
                Error.Unauthorized(PlatformErrorCodes.OperatorInvalidCredentials, "Invalid credentials.")));
    }

    private sealed class StubRefreshTokenOwnerLookup : IRefreshTokenOwnerLookup
    {
        private readonly object _gate = new();

        public Func<string, RefreshTokenOwner?>? Resolver { get; set; }

        public Exception? Exception { get; set; }

        public List<string> SeenHashes { get; } = [];

        public Task<RefreshTokenOwner?> FindOwnerAsync(
            string tokenHash,
            CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                SeenHashes.Add(tokenHash);
            }

            if (Exception is not null)
            {
                throw Exception;
            }

            return Task.FromResult(Resolver?.Invoke(tokenHash));
        }
    }

    private sealed class StubTokenService : ITokenService
    {
        public string GenerateAccessToken(
            UserId userId,
            TenantId tenantId,
            string email,
            IReadOnlyList<string>? roles = null,
            IReadOnlyList<string>? permissions = null) => "token";

        public string GenerateRefreshToken() => "refresh";

        public string HashRefreshToken(string rawToken) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken))).ToLowerInvariant();

        public System.Security.Claims.ClaimsPrincipal? ValidateToken(string token) => null;
    }
}
