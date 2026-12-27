using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Construction.Platform.Api.RateLimiting;

public enum ClientIpResolutionStatus
{
    Resolved,
    Unavailable
}

public readonly record struct ClientIpResolution(
    ClientIpResolutionStatus Status,
    string? PartitionKey);

/// <summary>
/// Resolves a reliable client IP after trusted forwarded-header processing.
/// Production-like environments fail closed when no reliable IP is available.
/// </summary>
public interface IClientIpResolver
{
    ClientIpResolution Resolve(HttpContext context);
}

public sealed class ClientIpResolver : IClientIpResolver
{
    private readonly IOptions<PlatformAuthRateLimitingOptions> _options;
    private readonly IHostEnvironment _environment;
    private readonly TrustedProxyConfiguration _trustedProxyConfiguration;

    public ClientIpResolver(
        IOptions<PlatformAuthRateLimitingOptions> options,
        IHostEnvironment environment,
        TrustedProxyConfiguration trustedProxyConfiguration)
    {
        _options = options;
        _environment = environment;
        _trustedProxyConfiguration = trustedProxyConfiguration;
    }

    public ClientIpResolution Resolve(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var options = _options.Value;

        if (PlatformAuthRateLimitingOptions.IsDevelopmentOrTesting(_environment)
            && options.SimulatedClientIp.Enabled
            && context.Request.Headers.TryGetValue(options.SimulatedClientIp.HeaderName, out var simulatedValues))
        {
            var simulatedRaw = simulatedValues.ToString().Trim();
            if (!IPAddress.TryParse(simulatedRaw, out var simulated))
            {
                return new ClientIpResolution(ClientIpResolutionStatus.Unavailable, null);
            }

            return new ClientIpResolution(
                ClientIpResolutionStatus.Resolved,
                NormalizeForPartition(simulated));
        }

        var remote = context.Connection.RemoteIpAddress;
        if (remote is null
            || IPAddress.Any.Equals(remote)
            || IPAddress.IPv6Any.Equals(remote))
        {
            return new ClientIpResolution(ClientIpResolutionStatus.Unavailable, null);
        }

        // ForwardedHeaders replaces RemoteIpAddress with the forwarded client IP only when
        // a trusted proxy supplied a usable X-Forwarded-For chain. In production-like
        // environments, an unresolved peer that is still one of our trusted proxies means
        // the real client IP is unavailable: fail closed instead of keying users by the
        // shared proxy egress address.
        if (!PlatformAuthRateLimitingOptions.IsDevelopmentOrTesting(_environment)
            && _trustedProxyConfiguration.IsTrustedProxy(remote))
        {
            return new ClientIpResolution(ClientIpResolutionStatus.Unavailable, null);
        }

        return new ClientIpResolution(
            ClientIpResolutionStatus.Resolved,
            NormalizeForPartition(remote));
    }

    public static string NormalizeForPartition(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
        {
            var bytes = address.GetAddressBytes();
            for (var i = 8; i < bytes.Length; i++)
            {
                bytes[i] = 0;
            }

            return new IPAddress(bytes) + "/64";
        }

        return address.ToString();
    }
}
