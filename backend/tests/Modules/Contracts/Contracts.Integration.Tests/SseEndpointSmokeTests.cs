using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Construction.Kernel.Tenancy;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Security.Claims;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Encodings.Web;
using Xunit;

namespace Construction.Contracts.Integration.Tests;

public sealed class SseEndpointSmokeTests : IClassFixture<SseEndpointSmokeTests.Factory>
{
    private readonly Factory _factory;

    public SseEndpointSmokeTests(Factory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Stream_ReceivesPing_WhenBroadcasterPublishes()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", "11111111-2222-3333-4444-555555555556");
        client.DefaultRequestHeaders.Add("X-Test-Tenant", "11111111-2222-3333-4444-555555555556");
        client.DefaultRequestHeaders.Add("X-Test-Perms", "platform.notification.view");

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/platform/notifications/inbox/stream");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var tenantId = Guid.Parse("11111111-2222-3333-4444-555555555556");
        var userId = Guid.Parse("11111111-2222-3333-4444-555555555556");

        _ = Task.Run(async () =>
        {
            await Task.Delay(500, cts.Token);
            var broadcaster = _factory.Services.GetRequiredService<INotificationBroadcaster>();
            broadcaster.Publish(tenantId, userId, new NotificationPing(TimeProvider.System.GetUtcNow()));
        }, cts.Token);

        await using var stream = await response.Content.ReadAsStreamAsync(cts.Token);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var received = false;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        while (System.Diagnostics.Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(15) && !received)
        {
            var line = await reader.ReadLineAsync(cts.Token);
            if (line is null) break;
            if (line.StartsWith("event: notification", StringComparison.Ordinal))
            {
                received = true;
                break;
            }
        }

        Assert.True(received, "Did not receive an SSE notification event.");
    }

    public sealed class Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ITenantContext>();
                services.RemoveAll<ITenantSetter>();
                var ctx = new AsyncLocalTenantContext();
                services.AddSingleton<ITenantContext>(ctx);
                services.AddSingleton<ITenantSetter>(ctx);

                services.AddAuthentication("Test")
                    .AddScheme<AuthenticationSchemeOptions, HttpTestAuthHandler>("Test", _ => { });

                services.PostConfigure<AuthenticationOptions>(o =>
                {
                    o.DefaultAuthenticateScheme = "Test";
                    o.DefaultChallengeScheme = "Test";
                });

                services.AddAuthorization(o =>
                {
                    o.AddPolicy("platform.notification.view", p => p.RequireClaim("perm", "platform.notification.view"));
                });
            });
        }
    }
}

internal sealed class AsyncLocalTenantContext : ITenantContext, ITenantSetter
{
    private static readonly AsyncLocal<TenantId?> CurrentTenant = new();

    public bool HasTenant => CurrentTenant.Value.HasValue;
    public TenantId Current => CurrentTenant.Value ?? throw new InvalidOperationException("No tenant.");
    public void SetTenant(TenantId tenantId) => CurrentTenant.Value = tenantId;
    public IDisposable BeginScope(TenantId tenantId)
    {
        var previous = CurrentTenant.Value;
        CurrentTenant.Value = tenantId;
        return new Scope(() => CurrentTenant.Value = previous);
    }
    private sealed class Scope(Action onDispose) : IDisposable
    {
        private Action? _onDispose = onDispose;
        public void Dispose() => Interlocked.Exchange(ref _onDispose, null)?.Invoke();
    }
}

internal sealed class HttpTestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Test-User", out var userVal))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var tenant = Request.Headers["X-Test-Tenant"].ToString();
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userVal.ToString()),
            new("sub", userVal.ToString()),
            new("tid", tenant),
            new("tenant_id", tenant),
        };
        foreach (var perm in Request.Headers["X-Test-Perms"].ToString()
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            claims.Add(new Claim("perm", perm));
        }

        var identity = new ClaimsIdentity(claims, "Test");
        var principal = new ClaimsPrincipal(identity);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(principal, "Test")));
    }
}
