using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Construction.Platform.Api.RateLimiting;

public sealed record EndpointRateLimiters(
    BoundedFixedWindowRateLimiter Ip,
    BoundedFixedWindowRateLimiter Account);

/// <summary>
/// Owns the PLT-233 limiters for tenant login, tenant refresh, and operator login.
/// </summary>
public sealed class PlatformAuthRateLimitRegistry : IDisposable
{
    public PlatformAuthRateLimitRegistry(
        IOptions<PlatformAuthRateLimitingOptions> options,
        ILoggerFactory loggerFactory,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var value = options.Value;
        var logger = loggerFactory.CreateLogger("Construction.Platform.RateLimiting");
        var window = PlatformAuthRateLimitingOptions.FixedWindow;

        TenantLogin = new EndpointRateLimiters(
            new BoundedFixedWindowRateLimiter(
                "tenant-login",
                "ip",
                "tenant",
                PlatformAuthRateLimitingOptions.TenantLoginIpPermitLimit,
                window,
                value.Capacities.TenantLoginIp,
                timeProvider,
                logger),
            new BoundedFixedWindowRateLimiter(
                "tenant-login",
                "account",
                "tenant",
                PlatformAuthRateLimitingOptions.TenantLoginAccountPermitLimit,
                window,
                value.Capacities.TenantLoginAccount,
                timeProvider,
                logger));

        TenantRefresh = new EndpointRateLimiters(
            new BoundedFixedWindowRateLimiter(
                "tenant-refresh",
                "ip",
                "tenant",
                PlatformAuthRateLimitingOptions.TenantRefreshIpPermitLimit,
                window,
                value.Capacities.TenantRefreshIp,
                timeProvider,
                logger),
            new BoundedFixedWindowRateLimiter(
                "tenant-refresh",
                "account",
                "tenant",
                PlatformAuthRateLimitingOptions.TenantRefreshAccountPermitLimit,
                window,
                value.Capacities.TenantRefreshAccount,
                timeProvider,
                logger));

        OperatorLogin = new EndpointRateLimiters(
            new BoundedFixedWindowRateLimiter(
                "operator-login",
                "ip",
                "operator",
                PlatformAuthRateLimitingOptions.OperatorLoginIpPermitLimit,
                window,
                value.Capacities.OperatorLoginIp,
                timeProvider,
                logger),
            new BoundedFixedWindowRateLimiter(
                "operator-login",
                "account",
                "operator",
                PlatformAuthRateLimitingOptions.OperatorLoginAccountPermitLimit,
                window,
                value.Capacities.OperatorLoginAccount,
                timeProvider,
                logger));

        InvalidRefresh = new SharedFixedWindowRateLimiter(
            "tenant-refresh",
            "invalid_refresh",
            "tenant",
            value.InvalidRefresh.PermitLimit,
            TimeSpan.FromMinutes(value.InvalidRefresh.WindowMinutes),
            timeProvider,
            logger);
    }

    public EndpointRateLimiters TenantLogin { get; }

    public EndpointRateLimiters TenantRefresh { get; }

    public EndpointRateLimiters OperatorLogin { get; }

    public SharedFixedWindowRateLimiter InvalidRefresh { get; }

    public void Dispose()
    {
        TenantLogin.Ip.Dispose();
        TenantLogin.Account.Dispose();
        TenantRefresh.Ip.Dispose();
        TenantRefresh.Account.Dispose();
        OperatorLogin.Ip.Dispose();
        OperatorLogin.Account.Dispose();
    }
}
