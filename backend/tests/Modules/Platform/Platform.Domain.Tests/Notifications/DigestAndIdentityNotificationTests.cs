using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Core.Domain.Notifications;
using Construction.Platform.Infrastructure.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Construction.Platform.Domain.Tests.Notifications;

/// <summary>
/// PLT-209-B unit tests: what the digest may include, its stable per-day identity, and the three
/// Platform handlers that notify a real recipient or the tenant's own audience.
/// </summary>
public sealed class DigestAndIdentityNotificationTests
{
    private static readonly Guid Tenant = Guid.Parse("8d111111-1111-7111-8111-111111111111");
    private static readonly Guid User = Guid.Parse("8d222222-2222-7222-8222-222222222222");
    private static readonly Guid Admin = Guid.Parse("8d333333-3333-7333-8333-333333333333");

    [Theory]
    [InlineData("cost", "normal", "daily", true)]
    [InlineData("cost", "normal", "immediate", false)]
    [InlineData("cost", "normal", "off", false)]
    [InlineData("cost", "high", "daily", false)]
    [InlineData("cost", "urgent", "daily", false)]
    [InlineData("approval", "normal", "daily", false)]
    [InlineData("security", "normal", "daily", false)]
    public void DigestEligible_follows_the_approved_policy(
        string category, string priority, string digestMode, bool eligible)
    {
        Assert.Equal(eligible, NotificationRules.DigestEligible(category, priority, digestMode));
    }

    [Fact]
    public void DigestIntentId_is_stable_per_user_and_day()
    {
        var first = NotificationRules.DigestIntentId(User, new DateOnly(2026, 12, 13));
        var again = NotificationRules.DigestIntentId(User, new DateOnly(2026, 12, 13));
        var nextDay = NotificationRules.DigestIntentId(User, new DateOnly(2026, 12, 14));

        Assert.Equal(first, again);
        Assert.NotEqual(first, nextDay);
    }

    [Fact]
    public async Task UserInvited_notifies_the_invited_user_with_the_roles()
    {
        var (provider, captured, tenantContext) = Provider();
        var handler = new UserInvitedNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(), tenantContext,
            NullLogger<UserInvitedNotificationHandler>.Instance);

        await handler.HandleAsync(new EventEnvelope<UserInvitedEvent>(
            Guid.CreateVersion7(), UserInvitedEvent.EventTypeName, DateTimeOffset.UtcNow,
            Tenant, null, null, Guid.CreateVersion7(), null,
            new UserInvitedEvent(User, "user@example.test", ["tenant_admin", "finance_controller"],
                Guid.CreateVersion7(), Guid.CreateVersion7(), DateTimeOffset.UtcNow.AddDays(7))));

        var intent = Assert.Single(captured);
        Assert.Equal("platform.user_invited", intent.TemplateCode);
        Assert.Equal(User, Assert.Single(intent.Recipients).UserId);
        Assert.Equal("tenant_admin, finance_controller", intent.Parameters["roles"]);
        Assert.Equal("/invitations/accept", intent.Link);
        Assert.Equal("user_invitation", intent.EntityType);
        Assert.NotNull(intent.EntityId);
    }

    [Fact]
    public async Task PlanChanged_notifies_the_tenant_audience()
    {
        var (provider, captured, tenantContext) = Provider(Admin);
        var handler = new TenantPlanChangedNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(), tenantContext,
            new FakeAudience([Admin]), NullLogger<TenantPlanChangedNotificationHandler>.Instance);

        await handler.HandleAsync(new EventEnvelope<PlanChangedEvent>(
            Guid.CreateVersion7(), PlanChangedEvent.EventTypeName, DateTimeOffset.UtcNow,
            Tenant, null, null, Guid.CreateVersion7(), null,
            new PlanChangedEvent(Tenant, "starter", "growth", 3, DateTimeOffset.UtcNow)));

        var intent = Assert.Single(captured);
        Assert.Equal("platform.tenant_plan_changed", intent.TemplateCode);
        Assert.Equal(Admin, Assert.Single(intent.Recipients).UserId);
        Assert.Equal("growth", intent.Parameters["newPlan"]);
        Assert.Null(intent.Link);
        Assert.Equal("tenant_plan", intent.EntityType);
    }

    [Fact]
    public async Task EntitlementChanged_notifies_the_tenant_audience()
    {
        var (provider, captured, tenantContext) = Provider(Admin);
        var handler = new EntitlementChangedNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(), tenantContext,
            new FakeAudience([Admin]), NullLogger<EntitlementChangedNotificationHandler>.Instance);

        await handler.HandleAsync(new EventEnvelope<EntitlementChangedEvent>(
            Guid.CreateVersion7(), EntitlementChangedEvent.EventTypeName, DateTimeOffset.UtcNow,
            Tenant, null, null, Guid.CreateVersion7(), null,
            new EntitlementChangedEvent(Tenant, "cost", "enabled", "disabled", 4, DateTimeOffset.UtcNow)));

        var intent = Assert.Single(captured);
        Assert.Equal("platform.entitlement_changed", intent.TemplateCode);
        Assert.Equal("cost", intent.Parameters["moduleCode"]);
        Assert.Equal("disabled", intent.Parameters["newStatus"]);
        Assert.Null(intent.Link);
        Assert.Equal("tenant_entitlement", intent.EntityType);
    }

    [Fact]
    public async Task Empty_audience_creates_no_intent()
    {
        var (provider, captured, tenantContext) = Provider();
        var handler = new TenantPlanChangedNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(), tenantContext,
            new FakeAudience([]), NullLogger<TenantPlanChangedNotificationHandler>.Instance);

        await handler.HandleAsync(new EventEnvelope<PlanChangedEvent>(
            Guid.CreateVersion7(), PlanChangedEvent.EventTypeName, DateTimeOffset.UtcNow,
            Tenant, null, null, Guid.CreateVersion7(), null,
            new PlanChangedEvent(Tenant, "starter", "growth", 3, DateTimeOffset.UtcNow)));

        Assert.Empty(captured);
    }

    private static (ServiceProvider, List<NotificationIntent>, SettableTenantContext) Provider(
        params Guid[] _)
    {
        var tenantContext = new SettableTenantContext();
        var captured = new List<NotificationIntent>();
        var services = new ServiceCollection();
        services.AddSingleton<ITenantContext>(tenantContext);
        services.AddSingleton<ITenantSetter>(tenantContext);
        services.AddSingleton<INotificationSender>(new RecordingSender(captured));
        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        return (provider, captured, tenantContext);
    }

    private sealed class FakeAudience(Guid[] users) : INotificationAudienceResolver
    {
        public Task<IReadOnlyList<Guid>> ResolveUsersWithPermissionAsync(
            Guid tenantId,
            string permissionCode,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>(users);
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
