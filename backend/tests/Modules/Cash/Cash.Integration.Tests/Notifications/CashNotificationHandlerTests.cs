using Construction.Cash.Contracts.Events;
using Construction.Cash.Infrastructure.Outbox;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence.Tenancy;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Construction.Cash.Integration.Tests.Notifications;

/// <summary>
/// PLT-209 Phase 4: the Cash handlers notify the tenant's forecast audience, and a shortfall is
/// high priority so it is not held by quiet hours.
/// </summary>
public sealed class CashNotificationHandlerTests
{
    private static readonly Guid Tenant = Guid.Parse("5c111111-1111-7111-8111-111111111111");
    private static readonly Guid Project = Guid.Parse("5c222222-2222-7222-8222-222222222222");
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Viewer = Guid.Parse("5c333333-3333-7333-8333-333333333333");

    [Fact]
    public async Task Refreshed_forecast_notifies_the_forecast_viewers()
    {
        var (provider, captured, audience, tenantContext) = Provider(Viewer);
        var handler = new ForecastRefreshedNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(), tenantContext, audience,
            NullLogger<ForecastRefreshedNotificationHandler>.Instance);

        await handler.HandleAsync(new EventEnvelope<ForecastRefreshedV1>(
            Guid.CreateVersion7(), ForecastRefreshedV1.EventTypeName, FixedNow,
            Tenant, Project, null, Guid.CreateVersion7(), null,
            new ForecastRefreshedV1(Project, new DateOnly(2026, 12, 14), 13, 120_000m, 0, new DateOnly(2026, 12, 13))));

        var intent = Assert.Single(captured);
        Assert.Equal("cash.forecast_refreshed", intent.TemplateCode);
        Assert.Equal("normal", intent.Priority);
        Assert.Equal("cash.forecast.view", audience.LastPermission);
        Assert.Equal("/cash/forecast", intent.Link);
        Assert.Equal("cash_forecast", intent.EntityType);
        Assert.Equal(Project, intent.ProjectId);
        Assert.Equal("cash", intent.ModuleCode);
    }

    [Fact]
    public async Task Shortfall_is_high_priority()
    {
        var (provider, captured, audience, tenantContext) = Provider(Viewer);
        var handler = new ShortfallDetectedNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(), tenantContext, audience,
            NullLogger<ShortfallDetectedNotificationHandler>.Instance);

        await handler.HandleAsync(new EventEnvelope<ShortfallDetectedV1>(
            Guid.CreateVersion7(), ShortfallDetectedV1.EventTypeName, FixedNow,
            Tenant, Project, null, Guid.CreateVersion7(), null,
            new ShortfallDetectedV1(Project, new DateOnly(2026, 12, 14), 2, -50_000m,
                new DateOnly(2026, 12, 21), 0m)));

        var intent = Assert.Single(captured);
        Assert.Equal("cash.shortfall_detected", intent.TemplateCode);
        Assert.Equal("high", intent.Priority);
        Assert.Equal(2, intent.Parameters["shortfallWeekCount"]);
        Assert.Equal("/cash/forecast", intent.Link);
        Assert.Equal(Project, intent.ProjectId);
    }

    private static (ServiceProvider, List<NotificationIntent>, FakeAudience, SettableTenantContext) Provider(
        params Guid[] users)
    {
        var tenantContext = new SettableTenantContext();
        var captured = new List<NotificationIntent>();
        var audience = new FakeAudience(users);
        var services = new ServiceCollection();
        services.AddSingleton<ITenantContext>(tenantContext);
        services.AddSingleton<ITenantSetter>(tenantContext);
        services.AddSingleton<INotificationSender>(new RecordingSender(captured));
        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        return (provider, captured, audience, tenantContext);
    }

    private sealed class FakeAudience(Guid[] users) : INotificationAudienceResolver
    {
        public string? LastPermission { get; private set; }

        public Task<IReadOnlyList<Guid>> ResolveUsersWithPermissionAsync(
            Guid tenantId,
            string permissionCode,
            CancellationToken cancellationToken = default)
        {
            LastPermission = permissionCode;
            return Task.FromResult<IReadOnlyList<Guid>>(users);
        }
    }

    private sealed class RecordingSender(List<NotificationIntent> captured) : INotificationSender
    {
        public Task<NotificationResult> EnqueueAsync(
            NotificationIntent intent,
            CancellationToken cancellationToken = default)
        {
            captured.Add(intent);
            return Task.FromResult(new NotificationResult(
                NotificationOutcome.Created, intent.Recipients.Count, 0, 0, []));
        }
    }
}
