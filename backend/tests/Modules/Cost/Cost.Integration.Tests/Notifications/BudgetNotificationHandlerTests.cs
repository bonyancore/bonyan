using Construction.Cost.Contracts.Events;
using Construction.Cost.Infrastructure.Outbox;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence.Tenancy;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Construction.Cost.Integration.Tests.Notifications;

/// <summary>
/// PLT-209 Phase 4: the budget handlers ask the audience resolver for the tenant's budget viewers
/// and send one intent to all of them. They do not invent recipients.
/// </summary>
public sealed class BudgetNotificationHandlerTests
{
    private static readonly Guid Tenant = Guid.Parse("6b111111-1111-7111-8111-111111111111");
    private static readonly Guid Project = Guid.Parse("6b222222-2222-7222-8222-222222222222");
    private static readonly Guid Budget = Guid.Parse("6b333333-3333-7333-8333-333333333333");
    private static readonly Guid ViewerA = Guid.Parse("6b444444-4444-7444-8444-444444444444");
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid ViewerB = Guid.Parse("6b555555-5555-7555-8555-555555555555");

    [Fact]
    public async Task Approved_notifies_every_budget_viewer()
    {
        var (provider, captured, audience, tenantContext) = Provider(ViewerA, ViewerB);
        var handler = new BudgetApprovedNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(), tenantContext, audience,
            NullLogger<BudgetApprovedNotificationHandler>.Instance);

        await handler.HandleAsync(new EventEnvelope<BudgetApprovedV1>(
            Guid.CreateVersion7(), BudgetApprovedV1.EventTypeName, FixedNow,
            Tenant, Project, Guid.CreateVersion7(), Guid.CreateVersion7(), null,
            new BudgetApprovedV1(Budget, Project, 1, 250_000m, "EGP", [])));

        var intent = Assert.Single(captured);
        Assert.Equal("cost.budget_approved", intent.TemplateCode);
        Assert.Equal([ViewerA, ViewerB], intent.Recipients.Select(r => r.UserId).OrderBy(id => id));
        Assert.Equal(1, intent.Parameters["version"]);
        Assert.Equal(250_000m, intent.Parameters["amount"]);
        Assert.Equal(Project, intent.ProjectId);
        Assert.Equal("cost.budget.view", audience.LastPermission);
        Assert.Equal($"/cost/budgets?budgetId={Budget}", intent.Link);
        Assert.Equal("budget", intent.EntityType);
        Assert.Equal(Budget, intent.EntityId);
        Assert.Equal("cost", intent.ModuleCode);
    }

    [Fact]
    public async Task Revised_carries_the_previous_version()
    {
        var (provider, captured, audience, tenantContext) = Provider(ViewerA);
        var handler = new BudgetRevisedNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(), tenantContext, audience,
            NullLogger<BudgetRevisedNotificationHandler>.Instance);

        await handler.HandleAsync(new EventEnvelope<BudgetRevisedV1>(
            Guid.CreateVersion7(), BudgetRevisedV1.EventTypeName, FixedNow,
            Tenant, Project, Guid.CreateVersion7(), Guid.CreateVersion7(), null,
            new BudgetRevisedV1(Budget, Project, 3, 2, "revision", "scope change", 300_000m, "EGP", [])));

        var intent = Assert.Single(captured);
        Assert.Equal(3, intent.Parameters["version"]);
        Assert.Equal(2, intent.Parameters["previousVersion"]);
        Assert.Equal($"/cost/budgets?budgetId={Budget}", intent.Link);
        Assert.Equal("budget", intent.EntityType);
        Assert.Equal(Budget, intent.EntityId);
    }

    [Fact]
    public async Task No_audience_means_no_intent()
    {
        var (provider, captured, audience, tenantContext) = Provider();
        var handler = new BudgetApprovedNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(), tenantContext, audience,
            NullLogger<BudgetApprovedNotificationHandler>.Instance);

        await handler.HandleAsync(new EventEnvelope<BudgetApprovedV1>(
            Guid.CreateVersion7(), BudgetApprovedV1.EventTypeName, FixedNow,
            Tenant, Project, null, Guid.CreateVersion7(), null,
            new BudgetApprovedV1(Budget, Project, 1, 1m, "EGP", [])));

        Assert.Empty(captured);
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
