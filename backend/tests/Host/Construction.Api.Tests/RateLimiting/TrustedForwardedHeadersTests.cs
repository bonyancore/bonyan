using System.Net;
using Construction.Platform.Api.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Construction.Api.Tests.RateLimiting;

public sealed class TrustedForwardedHeadersTests
{
    [Fact]
    public async Task TrustedProxy_ProvidesClientIp_AndUntrustedProxyCannotSpoof()
    {
        var configuration = TrustedProxyConfiguration.Parse(new PlatformAuthRateLimitingOptions
        {
            HmacSecret = new string('a', 32),
            TrustedProxies = new TrustedProxyOptions
            {
                Proxies = ["10.0.0.1"],
                ForwardLimit = 1
            }
        });

        using var host = await BuildForwardedHostAsync(configuration);
        using var client = host.GetTestClient();

        var trusted = await SendAsync(client, remoteIp: "10.0.0.1", forwardedFor: "203.0.113.7");
        Assert.Equal("203.0.113.7", trusted);

        var untrusted = await SendAsync(client, remoteIp: "10.0.0.2", forwardedFor: "203.0.113.7");
        Assert.Equal("10.0.0.2", untrusted);
    }

    [Fact]
    public async Task TrustedNetwork_ProvidesClientIp()
    {
        var configuration = TrustedProxyConfiguration.Parse(new PlatformAuthRateLimitingOptions
        {
            HmacSecret = new string('a', 32),
            TrustedProxies = new TrustedProxyOptions
            {
                Networks = ["10.0.0.0/24"],
                ForwardLimit = 1
            }
        });

        using var host = await BuildForwardedHostAsync(configuration);
        using var client = host.GetTestClient();

        var result = await SendAsync(client, remoteIp: "10.0.0.9", forwardedFor: "203.0.113.9");
        Assert.Equal("203.0.113.9", result);
    }

    [Fact]
    public void BuildOptions_ClearsDefaults_AndUsesOnlyExplicitConfiguration()
    {
        var configuration = TrustedProxyConfiguration.Parse(new PlatformAuthRateLimitingOptions
        {
            HmacSecret = new string('a', 32),
            TrustedProxies = new TrustedProxyOptions
            {
                Proxies = ["192.0.2.10"],
                Networks = ["198.51.100.0/24"],
                ForwardLimit = 2
            }
        });

        var options = configuration.BuildForwardedHeadersOptions();

        Assert.Equal(ForwardedHeaders.XForwardedFor, options.ForwardedHeaders);
        Assert.Equal(2, options.ForwardLimit);
        Assert.Contains(IPAddress.Parse("192.0.2.10"), options.KnownProxies);
        Assert.DoesNotContain(IPAddress.Loopback, options.KnownProxies);
        Assert.Contains(options.KnownIPNetworks, n => n.BaseAddress.Equals(IPAddress.Parse("198.51.100.0")) && n.PrefixLength == 24);
        Assert.DoesNotContain(options.KnownIPNetworks, n => n.BaseAddress.Equals(IPAddress.Parse("127.0.0.0")));
    }

    [Fact]
    public void Resolver_NormalizesIPv4AndIPv6Slash64()
    {
        var environment = new TestHostEnvironment("Development");
        var options = Options.Create(new PlatformAuthRateLimitingOptions
        {
            HmacSecret = new string('a', 32),
            TrustedProxies = new TrustedProxyOptions { ForwardLimit = 1 }
        });
        var resolver = new ClientIpResolver(options, environment, TrustedProxyConfiguration.Parse(options.Value));

        var ipv4Context = new DefaultHttpContext();
        ipv4Context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.5");
        Assert.Equal("203.0.113.5", resolver.Resolve(ipv4Context).PartitionKey);

        var ipv6A = new DefaultHttpContext();
        ipv6A.Connection.RemoteIpAddress = IPAddress.Parse("2001:db8:abcd:12:1111:2222:3333:4444");
        var ipv6B = new DefaultHttpContext();
        ipv6B.Connection.RemoteIpAddress = IPAddress.Parse("2001:db8:abcd:12:aaaa:bbbb:cccc:dddd");
        var ipv6Other = new DefaultHttpContext();
        ipv6Other.Connection.RemoteIpAddress = IPAddress.Parse("2001:db8:abcd:13::1");

        var keyA = resolver.Resolve(ipv6A).PartitionKey;
        var keyB = resolver.Resolve(ipv6B).PartitionKey;
        var keyOther = resolver.Resolve(ipv6Other).PartitionKey;

        Assert.Equal("2001:db8:abcd:12::/64", keyA);
        Assert.Equal(keyA, keyB);
        Assert.NotEqual(keyA, keyOther);
    }

    [Fact]
    public void SimulatedClientIp_RequiresExplicitDevelopmentConfiguration()
    {
        var options = new PlatformAuthRateLimitingOptions
        {
            HmacSecret = new string('a', 32),
            TrustedProxies = new TrustedProxyOptions { ForwardLimit = 1 },
            SimulatedClientIp = new SimulatedClientIpOptions
            {
                Enabled = true,
                HeaderName = "X-Test-Client-IP"
            }
        };
        var resolver = new ClientIpResolver(
            Options.Create(options),
            new TestHostEnvironment("Development"),
            TrustedProxyConfiguration.Parse(options));

        var context = new DefaultHttpContext();
        context.Request.Headers["X-Test-Client-IP"] = "203.0.113.20";
        Assert.Equal("203.0.113.20", resolver.Resolve(context).PartitionKey);

        var invalid = new DefaultHttpContext();
        invalid.Request.Headers["X-Test-Client-IP"] = "not-an-ip";
        Assert.Equal(ClientIpResolutionStatus.Unavailable, resolver.Resolve(invalid).Status);

        options.SimulatedClientIp.Enabled = false;
        var disabled = new DefaultHttpContext();
        disabled.Request.Headers["X-Test-Client-IP"] = "203.0.113.20";
        Assert.Equal(ClientIpResolutionStatus.Unavailable, resolver.Resolve(disabled).Status);
    }

    [Fact]
    public void SimulatedClientIp_IsIgnoredInProduction()
    {
        var options = new PlatformAuthRateLimitingOptions
        {
            HmacSecret = new string('a', 32),
            TrustedProxies = new TrustedProxyOptions { Proxies = ["10.0.0.1"], ForwardLimit = 1 },
            SimulatedClientIp = new SimulatedClientIpOptions { Enabled = true }
        };
        var resolver = new ClientIpResolver(
            Options.Create(options),
            new TestHostEnvironment("Production"),
            TrustedProxyConfiguration.Parse(options));

        var context = new DefaultHttpContext();
        context.Request.Headers["X-Test-Client-IP"] = "203.0.113.20";
        Assert.Equal(ClientIpResolutionStatus.Unavailable, resolver.Resolve(context).Status);
    }

    [Fact]
    public void Resolver_TrustedProxyWithoutResolvedForwardedClientIp_IsUnavailableInProduction()
    {
        var options = ValidOptions();
        options.TrustedProxies = new TrustedProxyOptions { Proxies = ["10.0.0.1"], ForwardLimit = 1 };
        var resolver = new ClientIpResolver(
            Options.Create(options),
            new TestHostEnvironment("Production"),
            TrustedProxyConfiguration.Parse(options));

        var proxyPeer = new DefaultHttpContext();
        proxyPeer.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");
        Assert.Equal(ClientIpResolutionStatus.Unavailable, resolver.Resolve(proxyPeer).Status);

        var forwardedClient = new DefaultHttpContext();
        forwardedClient.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.30");
        Assert.Equal("203.0.113.30", resolver.Resolve(forwardedClient).PartitionKey);
    }

    [Fact]
    public void OptionsValidation_AcceptsValidProductionConfiguration()
    {
        var options = ValidOptions();
        options.TrustedProxies = new TrustedProxyOptions
        {
            Proxies = ["10.0.0.1"],
            Networks = ["10.1.0.0/16"],
            ForwardLimit = 2
        };

        Assert.Null(options.Validate(new TestHostEnvironment("Production")));
    }

    [Fact]
    public void OptionsValidation_ProductionRequiresTrustedProxies()
    {
        var options = ValidOptions();
        var error = options.Validate(new TestHostEnvironment("Production"));
        Assert.NotNull(error);
        Assert.Contains("TrustedProxies", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("10.0.0.1", "not-a-cidr", 1)]
    [InlineData("not-an-ip", "10.0.0.0/8", 1)]
    [InlineData("10.0.0.1", "10.0.0.0/8", 0)]
    public void OptionsValidation_RejectsInvalidTrustedProxyValues(
        string proxy,
        string network,
        int forwardLimit)
    {
        var options = ValidOptions();
        options.TrustedProxies = new TrustedProxyOptions
        {
            Proxies = [proxy],
            Networks = [network],
            ForwardLimit = forwardLimit
        };

        Assert.NotNull(options.Validate(new TestHostEnvironment("Development")));
    }

    [Theory]
    [InlineData("0.0.0.0/0")]
    [InlineData("::/0")]
    public void OptionsValidation_RejectsUnrestrictedTrustedNetworks(string network)
    {
        var options = ValidOptions();
        options.TrustedProxies = new TrustedProxyOptions
        {
            Networks = [network],
            ForwardLimit = 1
        };

        var error = options.Validate(new TestHostEnvironment("Production"));
        Assert.NotNull(error);
        Assert.Contains("prefix length 0", error, StringComparison.Ordinal);
        Assert.Contains(network, error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0.0.0.0/0")]
    [InlineData("::/0")]
    public void Parse_RejectsUnrestrictedTrustedNetworks(string network)
    {
        var options = ValidOptions();
        options.TrustedProxies = new TrustedProxyOptions
        {
            Networks = [network],
            ForwardLimit = 1
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => TrustedProxyConfiguration.Parse(options));
        Assert.Contains("prefix length 0", exception.Message, StringComparison.Ordinal);
        Assert.Contains(network, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("10.0.0.0/24")]
    [InlineData("198.51.100.0/22")]
    [InlineData("2001:db8::/48")]
    [InlineData("2001:db8:abcd::/64")]
    public void OptionsValidation_AcceptsRestrictedTrustedNetworks(string network)
    {
        var options = ValidOptions();
        options.TrustedProxies = new TrustedProxyOptions
        {
            Networks = [network],
            ForwardLimit = 1
        };

        Assert.Null(options.Validate(new TestHostEnvironment("Production")));
        var configuration = TrustedProxyConfiguration.Parse(options);
        Assert.Single(configuration.Networks);
    }

    [Fact]
    public void OptionsValidation_RejectsMissingOrShortHmacSecret()
    {
        var options = ValidOptions();
        options.HmacSecret = "";
        Assert.NotNull(options.Validate(new TestHostEnvironment("Development")));

        options.HmacSecret = "too-short";
        Assert.NotNull(options.Validate(new TestHostEnvironment("Development")));
    }

    [Fact]
    public void OptionsValidation_RejectsSimulatedIpInProduction()
    {
        var options = ValidOptions();
        options.TrustedProxies = new TrustedProxyOptions { Proxies = ["10.0.0.1"], ForwardLimit = 1 };
        options.SimulatedClientIp = new SimulatedClientIpOptions { Enabled = true };

        Assert.NotNull(options.Validate(new TestHostEnvironment("Production")));
    }

    [Fact]
    public void OptionsValidation_AllowsNoTrustedProxiesInDevelopmentWithExplicitForwardLimit()
    {
        var options = ValidOptions();
        Assert.Null(options.Validate(new TestHostEnvironment("Development")));
    }

    [Fact]
    public void HostProgram_RegistersForwardedHeadersBeforeRateLimitingAndAuthentication()
    {
        string? programPath = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "backend", "src", "Host", "Construction.Api", "Program.cs");
            if (File.Exists(candidate))
            {
                programPath = candidate;
                break;
            }
        }

        Assert.NotNull(programPath);
        var source = File.ReadAllText(programPath);
        var forwarded = source.IndexOf("app.UsePlatformTrustedForwardedHeaders();", StringComparison.Ordinal);
        var platformRateLimit = source.IndexOf("app.UsePlatformAuthRateLimiting();", StringComparison.Ordinal);
        var authentication = source.IndexOf("app.UseAuthentication();", StringComparison.Ordinal);
        var legacyRateLimiter = source.IndexOf("app.UseRateLimiter();", StringComparison.Ordinal);

        Assert.True(forwarded >= 0, "UsePlatformTrustedForwardedHeaders is missing from Program.cs");
        Assert.True(platformRateLimit > forwarded, "Forwarded headers must run before platform auth rate limiting");
        Assert.True(authentication > platformRateLimit, "Platform auth rate limiting must run before authentication");
        Assert.True(legacyRateLimiter > authentication, "Authentication must run before the legacy rate limiter");
    }

    private static PlatformAuthRateLimitingOptions ValidOptions() => new()
    {
        HmacSecret = new string('a', 32),
        TrustedProxies = new TrustedProxyOptions { ForwardLimit = 1 }
    };

    private static async Task<IHost> BuildForwardedHostAsync(TrustedProxyConfiguration configuration)
    {
        var host = await new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.UseEnvironment("Development");
                web.ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddSingleton(configuration);
                });
                web.Configure(app =>
                {
                    app.Use(async (context, next) =>
                    {
                        if (context.Request.Headers.TryGetValue("X-Test-Remote-Ip", out var raw)
                            && IPAddress.TryParse(raw.ToString(), out var address))
                        {
                            context.Connection.RemoteIpAddress = address;
                        }

                        await next();
                    });
                    app.UseForwardedHeaders(configuration.BuildForwardedHeadersOptions());
                    app.Run(async context =>
                    {
                        await context.Response.WriteAsync(
                            context.Connection.RemoteIpAddress?.ToString() ?? "null");
                    });
                });
            })
            .StartAsync();

        return host;
    }

    private static async Task<string> SendAsync(HttpClient client, string remoteIp, string forwardedFor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.TryAddWithoutValidation("X-Test-Remote-Ip", remoteIp);
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", forwardedFor);
        using var response = await client.SendAsync(request);
        return (await response.Content.ReadAsStringAsync()).Trim();
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "Construction.Api.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
