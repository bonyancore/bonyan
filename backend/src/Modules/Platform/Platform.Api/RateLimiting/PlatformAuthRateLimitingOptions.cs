using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using IPNetwork = System.Net.IPNetwork;

namespace Construction.Platform.Api.RateLimiting;

/// <summary>
/// External configuration contract for PLT-233 authentication rate limiting.
/// No trusted proxy addresses, CIDRs, hop counts, or HMAC secrets are hardcoded.
/// </summary>
public sealed class PlatformAuthRateLimitingOptions
{
    public const string SectionName = "Platform:AuthRateLimiting";
    public const int HmacSecretMinBytes = 32;
    public const int MaxEmailLength = 254;
    public const string DefaultSimulatedClientIpHeader = "X-Test-Client-IP";

    public static readonly TimeSpan FixedWindow = TimeSpan.FromMinutes(15);

    public const int TenantLoginIpPermitLimit = 30;
    public const int TenantLoginAccountPermitLimit = 10;
    public const int TenantRefreshIpPermitLimit = 60;
    public const int TenantRefreshAccountPermitLimit = 20;
    public const int OperatorLoginIpPermitLimit = 20;
    public const int OperatorLoginAccountPermitLimit = 5;

    public const int DefaultTenantLoginIpCapacity = 15000;
    public const int DefaultTenantRefreshIpCapacity = 15000;
    public const int DefaultOperatorLoginIpCapacity = 5000;
    public const int DefaultTenantLoginAccountCapacity = 50000;
    public const int DefaultTenantRefreshAccountCapacity = 30000;
    public const int DefaultOperatorLoginAccountCapacity = 5000;

    public string HmacSecret { get; set; } = string.Empty;

    public TrustedProxyOptions TrustedProxies { get; set; } = new();

    public SimulatedClientIpOptions SimulatedClientIp { get; set; } = new();

    public InvalidRefreshLimitOptions InvalidRefresh { get; set; } = new();

    public RateLimitCapacityOptions Capacities { get; set; } = new();

    public string? Validate(IHostEnvironment environment)
    {
        if (string.IsNullOrWhiteSpace(HmacSecret)
            || System.Text.Encoding.UTF8.GetByteCount(HmacSecret) < HmacSecretMinBytes)
        {
            return $"Platform:AuthRateLimiting:HmacSecret is required and must be at least {HmacSecretMinBytes} bytes.";
        }

        if (TrustedProxies is null)
        {
            return "Platform:AuthRateLimiting:TrustedProxies is required.";
        }

        var strictEnvironment = !IsDevelopmentOrTesting(environment);
        var hasTrustedProxy = TrustedProxies.Proxies.Length > 0 || TrustedProxies.Networks.Length > 0;

        if (strictEnvironment && !hasTrustedProxy)
        {
            return "Platform:AuthRateLimiting:TrustedProxies must configure at least one proxy or network outside Development/Testing.";
        }

        if (TrustedProxies.ForwardLimit < 1)
        {
            return "Platform:AuthRateLimiting:TrustedProxies:ForwardLimit must be at least 1.";
        }

        foreach (var proxy in TrustedProxies.Proxies)
        {
            if (!IPAddress.TryParse(proxy, out _))
            {
                return $"Platform:AuthRateLimiting:TrustedProxies:Proxies contains an invalid IP address: '{proxy}'.";
            }
        }

        foreach (var network in TrustedProxies.Networks)
        {
            if (!TryParseCidr(network, out var parsedNetwork))
            {
                return $"Platform:AuthRateLimiting:TrustedProxies:Networks contains an invalid CIDR: '{network}'.";
            }

            if (parsedNetwork.PrefixLength == 0)
            {
                return $"Platform:AuthRateLimiting:TrustedProxies:Networks must not contain an unrestricted network (prefix length 0): '{network}'.";
            }
        }

        if (SimulatedClientIp is null)
        {
            return "Platform:AuthRateLimiting:SimulatedClientIp is required.";
        }

        if (SimulatedClientIp.Enabled && strictEnvironment)
        {
            return "Platform:AuthRateLimiting:SimulatedClientIp:Enabled is only allowed in Development or Testing.";
        }

        if (SimulatedClientIp.Enabled
            && (string.IsNullOrWhiteSpace(SimulatedClientIp.HeaderName)
                || !IsValidHeaderName(SimulatedClientIp.HeaderName)))
        {
            return "Platform:AuthRateLimiting:SimulatedClientIp:HeaderName must be a valid HTTP header name.";
        }

        if (InvalidRefresh is null
            || InvalidRefresh.PermitLimit < 1
            || InvalidRefresh.WindowMinutes < 1)
        {
            return "Platform:AuthRateLimiting:InvalidRefresh requires PermitLimit >= 1 and WindowMinutes >= 1.";
        }

        if (Capacities is null
            || Capacities.TenantLoginIp < 1
            || Capacities.TenantRefreshIp < 1
            || Capacities.OperatorLoginIp < 1
            || Capacities.TenantLoginAccount < 1
            || Capacities.TenantRefreshAccount < 1
            || Capacities.OperatorLoginAccount < 1)
        {
            return "Platform:AuthRateLimiting:Capacities values must all be at least 1.";
        }

        return null;
    }

    public static bool IsDevelopmentOrTesting(IHostEnvironment environment) =>
        environment.IsDevelopment()
        || environment.IsEnvironment("Testing");

    public static bool TryParseCidr(string? value, out IPNetwork network)
    {
        network = default;
        if (string.IsNullOrWhiteSpace(value) || !value.Contains('/', StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            network = IPNetwork.Parse(value);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool IsValidHeaderName(string value) =>
        value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_');
}

public sealed class TrustedProxyOptions
{
    public string[] Proxies { get; set; } = [];

    public string[] Networks { get; set; } = [];

    public int ForwardLimit { get; set; }
}

public sealed class SimulatedClientIpOptions
{
    public bool Enabled { get; set; }

    public string HeaderName { get; set; } = PlatformAuthRateLimitingOptions.DefaultSimulatedClientIpHeader;
}

public sealed class InvalidRefreshLimitOptions
{
    public int PermitLimit { get; set; } = 20;

    public int WindowMinutes { get; set; } = 15;
}

public sealed class RateLimitCapacityOptions
{
    public int TenantLoginIp { get; set; } = PlatformAuthRateLimitingOptions.DefaultTenantLoginIpCapacity;

    public int TenantRefreshIp { get; set; } = PlatformAuthRateLimitingOptions.DefaultTenantRefreshIpCapacity;

    public int OperatorLoginIp { get; set; } = PlatformAuthRateLimitingOptions.DefaultOperatorLoginIpCapacity;

    public int TenantLoginAccount { get; set; } = PlatformAuthRateLimitingOptions.DefaultTenantLoginAccountCapacity;

    public int TenantRefreshAccount { get; set; } = PlatformAuthRateLimitingOptions.DefaultTenantRefreshAccountCapacity;

    public int OperatorLoginAccount { get; set; } = PlatformAuthRateLimitingOptions.DefaultOperatorLoginAccountCapacity;
}

/// <summary>
/// Immutable parsed trusted-proxy configuration. Builds ASP.NET Core forwarded-header
/// options with defaults cleared so only explicitly configured proxies/networks are trusted.
/// </summary>
public sealed class TrustedProxyConfiguration
{
    private TrustedProxyConfiguration(
        IReadOnlyList<IPAddress> proxies,
        IReadOnlyList<IPNetwork> networks,
        int forwardLimit)
    {
        Proxies = proxies;
        Networks = networks;
        ForwardLimit = forwardLimit;
    }

    public IReadOnlyList<IPAddress> Proxies { get; }

    public IReadOnlyList<IPNetwork> Networks { get; }

    public int ForwardLimit { get; }

    public bool HasTrustedProxies => Proxies.Count > 0 || Networks.Count > 0;

    public bool IsTrustedProxy(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        foreach (var proxy in Proxies)
        {
            var normalized = proxy.IsIPv4MappedToIPv6 ? proxy.MapToIPv4() : proxy;
            if (normalized.Equals(address))
            {
                return true;
            }
        }

        foreach (var network in Networks)
        {
            if (network.Contains(address))
            {
                return true;
            }
        }

        return false;
    }

    public static TrustedProxyConfiguration Parse(PlatformAuthRateLimitingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var proxyOptions = options.TrustedProxies
            ?? throw new InvalidOperationException("Trusted proxy configuration is missing.");

        if (proxyOptions.ForwardLimit < 1)
        {
            throw new InvalidOperationException("TrustedProxies:ForwardLimit must be at least 1.");
        }

        var proxies = new List<IPAddress>();
        foreach (var raw in proxyOptions.Proxies)
        {
            if (!IPAddress.TryParse(raw, out var proxy))
            {
                throw new InvalidOperationException($"TrustedProxies contains an invalid IP address: '{raw}'.");
            }

            proxies.Add(proxy);
        }

        var networks = new List<IPNetwork>();
        foreach (var raw in proxyOptions.Networks)
        {
            if (!PlatformAuthRateLimitingOptions.TryParseCidr(raw, out var network))
            {
                throw new InvalidOperationException($"TrustedProxies contains an invalid CIDR: '{raw}'.");
            }

            if (network.PrefixLength == 0)
            {
                throw new InvalidOperationException(
                    $"TrustedProxies must not contain an unrestricted network (prefix length 0): '{raw}'.");
            }

            networks.Add(network);
        }

        return new TrustedProxyConfiguration(proxies, networks, proxyOptions.ForwardLimit);
    }

    public ForwardedHeadersOptions BuildForwardedHeadersOptions()
    {
        var forwarded = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor,
            ForwardLimit = ForwardLimit
        };
        forwarded.KnownProxies.Clear();
        forwarded.KnownIPNetworks.Clear();

        foreach (var proxy in Proxies)
        {
            forwarded.KnownProxies.Add(proxy);
        }

        foreach (var network in Networks)
        {
            forwarded.KnownIPNetworks.Add(network);
        }

        return forwarded;
    }
}

public sealed class PlatformAuthRateLimitingOptionsValidator
    : IValidateOptions<PlatformAuthRateLimitingOptions>
{
    private readonly IHostEnvironment _environment;

    public PlatformAuthRateLimitingOptionsValidator(IHostEnvironment environment)
    {
        _environment = environment;
    }

    public ValidateOptionsResult Validate(
        string? name,
        PlatformAuthRateLimitingOptions options)
    {
        var error = options.Validate(_environment);
        return error is null
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(error);
    }
}
