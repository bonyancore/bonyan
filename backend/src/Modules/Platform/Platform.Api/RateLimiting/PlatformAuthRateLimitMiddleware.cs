using System.Text;
using System.Text.Json;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Web.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Construction.Platform.Api.RateLimiting;

public enum PlatformAuthRateLimitEndpoint
{
    None,
    TenantLogin,
    TenantRefresh,
    OperatorLogin
}

/// <summary>
/// PLT-233 authentication rate-limit middleware. It runs after trusted forwarded-header
/// processing and before authentication/endpoint body binding. IP limits are evaluated first;
/// malformed login bodies count against the IP limit but never create account partitions.
/// </summary>
public sealed class PlatformAuthRateLimitMiddleware
{
    private const string TenantLoginPath = "/api/v1/platform/auth/login";
    private const string TenantRefreshPath = "/api/v1/platform/auth/refresh";
    private const string OperatorLoginPath = "/operator/v1/auth/login";

    private readonly RequestDelegate _next;

    public PlatformAuthRateLimitMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        PlatformAuthRateLimitRegistry registry,
        IClientIpResolver clientIpResolver,
        PlatformAuthPartitionKeyer partitionKeyer,
        IRefreshTokenOwnerLookup refreshTokenOwnerLookup,
        ITokenService tokenService,
        IHostEnvironment environment)
    {
        var endpoint = MatchEndpoint(context.Request);
        if (endpoint == PlatformAuthRateLimitEndpoint.None)
        {
            await _next(context);
            return;
        }

        var ipResolution = clientIpResolver.Resolve(context);
        RateLimitDecision? ipDecision = null;
        if (ipResolution.Status == ClientIpResolutionStatus.Resolved
            && ipResolution.PartitionKey is not null)
        {
            ipDecision = GetEndpointLimiters(registry, endpoint).Ip.TryAcquire(ipResolution.PartitionKey);
            if (!ipDecision.Value.Allowed)
            {
                await RateLimitProblemWriter.WriteRateLimitProblemAsync(
                    context,
                    ipDecision.Value.RetryAfter,
                    context.RequestAborted);
                return;
            }
        }
        else if (!PlatformAuthRateLimitingOptions.IsDevelopmentOrTesting(environment))
        {
            await RateLimitProblemWriter.WriteClientIpUnavailableAsync(
                context,
                context.RequestAborted);
            return;
        }

        var body = await ReadBodyAsync(context.Request, context.RequestAborted);
        if (endpoint is PlatformAuthRateLimitEndpoint.TenantLogin or PlatformAuthRateLimitEndpoint.OperatorLogin)
        {
            using var document = TryParseJson(body);
            if (document is not null
                && document.RootElement.ValueKind == JsonValueKind.Object
                && HasDuplicateProperty(document.RootElement, "email"))
            {
                // Ambiguous request (e.g. duplicate "email" with different casing).
                // IP attempt was already consumed; never create an account partition.
                await RateLimitProblemWriter.WriteAmbiguousRequestAsync(
                    context,
                    context.RequestAborted);
                return;
            }

            if (document is not null
                && document.RootElement.ValueKind == JsonValueKind.Object
                && TryGetStringProperty(document.RootElement, "email", out var email)
                && AccountEmailNormalizer.TryNormalize(email, out var normalizedEmail))
            {
                var key = endpoint == PlatformAuthRateLimitEndpoint.TenantLogin
                    ? partitionKeyer.CreateTenantLoginAccountKey(normalizedEmail)
                    : partitionKeyer.CreateOperatorLoginAccountKey(normalizedEmail);
                var accountDecision = GetEndpointLimiters(registry, endpoint).Account.TryAcquire(key);
                if (!accountDecision.Allowed)
                {
                    await RateLimitProblemWriter.WriteRateLimitProblemAsync(
                        context,
                        CombineRetryAfter(ipDecision, accountDecision),
                        context.RequestAborted);
                    return;
                }
            }
        }
        else
        {
            await EvaluateRefreshAccountAsync(
                context,
                body,
                registry,
                partitionKeyer,
                refreshTokenOwnerLookup,
                tokenService,
                ipDecision);
            if (context.Response.HasStarted)
            {
                return;
            }

            // EvaluateRefreshAccountAsync writes the response only on rejection; use a marker.
            if (context.Items.ContainsKey(RateLimitRejectedMarker))
            {
                return;
            }
        }

        await _next(context);
    }

    private const string RateLimitRejectedMarker = "__plt233_rate_limit_rejected";

    private static async Task EvaluateRefreshAccountAsync(
        HttpContext context,
        string body,
        PlatformAuthRateLimitRegistry registry,
        PlatformAuthPartitionKeyer partitionKeyer,
        IRefreshTokenOwnerLookup refreshTokenOwnerLookup,
        ITokenService tokenService,
        RateLimitDecision? ipDecision)
    {
        using var document = TryParseJson(body);
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (HasDuplicateProperty(document.RootElement, "refreshToken"))
        {
            // Ambiguous request: reject before any token hashing or database lookup.
            // IP attempt was already consumed; never charge an account partition.
            await RateLimitProblemWriter.WriteAmbiguousRequestAsync(
                context,
                context.RequestAborted);
            context.Items[RateLimitRejectedMarker] = true;
            return;
        }

        if (!TryGetStringProperty(document.RootElement, "refreshToken", out var rawToken))
        {
            return;
        }

        RateLimitDecision decision;
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            decision = registry.InvalidRefresh.TryAcquire();
        }
        else
        {
            var tokenHash = tokenService.HashRefreshToken(rawToken);
            var owner = await refreshTokenOwnerLookup.FindOwnerAsync(tokenHash, context.RequestAborted);
            if (owner is null)
            {
                decision = registry.InvalidRefresh.TryAcquire();
            }
            else
            {
                var key = partitionKeyer.CreateTenantRefreshAccountKey(owner.TenantId, owner.UserId);
                decision = registry.TenantRefresh.Account.TryAcquire(key);
            }
        }

        if (!decision.Allowed)
        {
            await RateLimitProblemWriter.WriteRateLimitProblemAsync(
                context,
                CombineRetryAfter(ipDecision, decision),
                context.RequestAborted);
            context.Items[RateLimitRejectedMarker] = true;
        }
    }

    private static EndpointRateLimiters GetEndpointLimiters(
        PlatformAuthRateLimitRegistry registry,
        PlatformAuthRateLimitEndpoint endpoint) =>
        endpoint switch
        {
            PlatformAuthRateLimitEndpoint.TenantLogin => registry.TenantLogin,
            PlatformAuthRateLimitEndpoint.TenantRefresh => registry.TenantRefresh,
            PlatformAuthRateLimitEndpoint.OperatorLogin => registry.OperatorLogin,
            _ => throw new InvalidOperationException("Unsupported rate-limit endpoint.")
        };

    private static TimeSpan CombineRetryAfter(RateLimitDecision? ipDecision, RateLimitDecision accountDecision)
    {
        var retryAfter = accountDecision.RetryAfter;
        if (ipDecision is { Allowed: false } && ipDecision.Value.RetryAfter > retryAfter)
        {
            retryAfter = ipDecision.Value.RetryAfter;
        }

        return retryAfter;
    }

    private static PlatformAuthRateLimitEndpoint MatchEndpoint(HttpRequest request)
    {
        if (!HttpMethods.IsPost(request.Method))
        {
            return PlatformAuthRateLimitEndpoint.None;
        }

        var path = request.Path.Value?.TrimEnd('/');
        if (string.Equals(path, TenantLoginPath, StringComparison.OrdinalIgnoreCase))
        {
            return PlatformAuthRateLimitEndpoint.TenantLogin;
        }

        if (string.Equals(path, TenantRefreshPath, StringComparison.OrdinalIgnoreCase))
        {
            return PlatformAuthRateLimitEndpoint.TenantRefresh;
        }

        if (string.Equals(path, OperatorLoginPath, StringComparison.OrdinalIgnoreCase))
        {
            return PlatformAuthRateLimitEndpoint.OperatorLogin;
        }

        return PlatformAuthRateLimitEndpoint.None;
    }

    private static async Task<string> ReadBodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.Body.CanSeek)
        {
            request.EnableBuffering();
        }

        request.Body.Position = 0;
        using var reader = new StreamReader(
            request.Body,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: false,
            bufferSize: 1024,
            leaveOpen: true);
        var body = await reader.ReadToEndAsync(cancellationToken);
        request.Body.Position = 0;
        return body;
    }

    private static JsonDocument? TryParseJson(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryGetStringProperty(JsonElement root, string name, out string? value)
    {
        value = null;
        var found = false;
        foreach (var property in root.EnumerateObject())
        {
            if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Ambiguous duplicate property: never pick the first or last value.
            if (found)
            {
                value = null;
                return false;
            }

            found = true;
            if (property.Value.ValueKind == JsonValueKind.String)
            {
                value = property.Value.GetString();
            }
        }

        return value is not null;
    }

    /// <summary>
    /// Returns true when the JSON object contains more than one property matching
    /// <paramref name="name"/> case-insensitively. Used to reject ambiguous security-sensitive
    /// properties before any account partition is calculated.
    /// </summary>
    private static bool HasDuplicateProperty(JsonElement root, string name)
    {
        var count = 0;
        foreach (var property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                count++;
                if (count > 1)
                {
                    return true;
                }
            }
        }

        return false;
    }
}

public static class PlatformAuthRateLimitingExtensions
{
    /// <summary>
    /// Configures ASP.NET Core Forwarded Headers middleware using only explicitly configured
    /// trusted proxies/networks and hop limit. Must run before Authentication and Rate Limiting.
    /// </summary>
    public static IApplicationBuilder UsePlatformTrustedForwardedHeaders(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var configuration = app.ApplicationServices.GetRequiredService<TrustedProxyConfiguration>();
        return app.UseForwardedHeaders(configuration.BuildForwardedHeadersOptions());
    }

    /// <summary>
    /// Applies the PLT-233 authentication policies. Must run after Forwarded Headers
    /// and before Authentication.
    /// </summary>
    public static IApplicationBuilder UsePlatformAuthRateLimiting(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.UseMiddleware<PlatformAuthRateLimitMiddleware>();
    }
}
