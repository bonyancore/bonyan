using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Infrastructure.Approvals;
using Construction.Platform.Infrastructure.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Construction.Platform.Domain.Tests.Notifications;

/// <summary>
/// PLT-209 Phase 3 unit tests: the approval handlers build the intent from the event payload only,
/// notify the approvers and the requester, and never invent a recipient.
/// </summary>
public sealed class ApprovalNotificationHandlerTests
{
    private static readonly Guid Tenant = Guid.Parse("7a111111-1111-7111-8111-111111111111");
    private static readonly Guid Instance = Guid.Parse("7a222222-2222-7222-8222-222222222222");
    private static readonly Guid Requester = Guid.Parse("7a333333-3333-7333-8333-333333333333");
    private static readonly Guid ApproverA = Guid.Parse("7a444444-4444-7444-8444-444444444444");
    private static readonly Guid ApproverB = Guid.Parse("7a555555-5555-7555-8555-555555555555");

    [Fact]
    public async Task Requested_notifies_every_approver_with_the_record_details()
    {
        var (provider, captured, tenantContext) = Provider();
        var handler = new ApprovalRequestedNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            tenantContext,
            NullLogger<ApprovalRequestedNotificationHandler>.Instance);

        await handler.HandleAsync(Envelope(ApprovalRequested(ApproverA, ApproverB, ApproverA)));

        var intent = Assert.Single(captured);
        Assert.Equal("approval.requested", intent.TemplateCode);
        Assert.Equal([ApproverA, ApproverB], intent.Recipients.Select(r => r.UserId).OrderBy(id => id));
        Assert.Equal("PO", intent.Parameters["recordType"]);
        Assert.Equal("PO-2026-0007", intent.Parameters["recordNumber"]);
        Assert.Equal("high", intent.Priority);
    }

    [Fact]
    public async Task Requested_without_approvers_creates_no_intent()
    {
        var (provider, captured, tenantContext) = Provider();
        var handler = new ApprovalRequestedNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            tenantContext,
            NullLogger<ApprovalRequestedNotificationHandler>.Instance);

        await handler.HandleAsync(Envelope(ApprovalRequested()));

        Assert.Empty(captured);
    }

    [Fact]
    public async Task Approved_notifies_the_requester_only()
    {
        var (provider, captured, tenantContext) = Provider();
        var handler = new ApprovalDecisionNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            tenantContext,
            NullLogger<ApprovalDecisionNotificationHandler>.Instance);

        await handler.HandleAsync(DecisionEnvelope("approved"));

        var intent = Assert.Single(captured);
        Assert.Equal("approval.approved", intent.TemplateCode);
        Assert.Equal(Requester, Assert.Single(intent.Recipients).UserId);
        Assert.Equal("PO-2026-0007", intent.Parameters["recordNumber"]);
    }

    [Fact]
    public async Task Rejected_uses_the_rejected_template()
    {
        var (provider, captured, tenantContext) = Provider();
        var handler = new ApprovalDecisionNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            tenantContext,
            NullLogger<ApprovalDecisionNotificationHandler>.Instance);

        await handler.HandleAsync(DecisionEnvelope("rejected"));

        Assert.Equal("approval.rejected", Assert.Single(captured).TemplateCode);
    }

    [Fact]
    public async Task Returned_and_cancelled_outcomes_do_not_use_decision_templates()
    {
        var (provider, captured, tenantContext) = Provider();
        var handler = new ApprovalDecisionNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            tenantContext,
            NullLogger<ApprovalDecisionNotificationHandler>.Instance);

        await handler.HandleAsync(DecisionEnvelope("returned"));
        await handler.HandleAsync(DecisionEnvelope("cancelled"));

        Assert.Empty(captured);
    }

    [Fact]
    public async Task Overdue_notification_uses_reminder_and_escalation_templates()
    {
        var (provider, captured, tenantContext) = Provider();
        var handler = new ApprovalOverdueNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            tenantContext,
            NullLogger<ApprovalOverdueNotificationHandler>.Instance);

        await handler.HandleAsync(OverdueEnvelope("reminder"));
        await handler.HandleAsync(OverdueEnvelope("escalation"));

        Assert.Collection(
            captured,
            reminder =>
            {
                Assert.Equal("approval.reminder", reminder.TemplateCode);
                Assert.Equal(ApproverA, Assert.Single(reminder.Recipients).UserId);
                Assert.Equal("PO-2026-0007", reminder.Parameters["recordNumber"]);
            },
            escalation =>
            {
                Assert.Equal("approval.escalation", escalation.TemplateCode);
                Assert.Equal(ApproverB, Assert.Single(escalation.Recipients).UserId);
            });
    }

    [Fact]
    public async Task Decision_without_a_requester_is_skipped()
    {
        var (provider, captured, tenantContext) = Provider();
        var handler = new ApprovalDecisionNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            tenantContext,
            NullLogger<ApprovalDecisionNotificationHandler>.Instance);

        await handler.HandleAsync(new EventEnvelope<ApprovalOutcomeEvent>(
            Guid.CreateVersion7(), ApprovalOutcomeEvent.ApprovedEventType, DateTimeOffset.UtcNow,
            Tenant, null, null, Guid.CreateVersion7(), null,
            new ApprovalOutcomeEvent(Instance, "PO", Guid.CreateVersion7(), "approved", 1000m, "EGP")));

        Assert.Empty(captured);
    }

    private static (ServiceProvider Provider, List<NotificationIntent> Captured, AsyncLocalTenantContext Tenant)
        Provider()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var captured = new List<NotificationIntent>();
        var services = new ServiceCollection();
        services.AddSingleton<ITenantContext>(tenantContext);
        services.AddSingleton<ITenantSetter>(tenantContext);
        services.AddSingleton<INotificationSender>(new RecordingSender(captured));
        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        return (provider, captured, tenantContext);
    }

    private static EventEnvelope<ApprovalRequestedEventV1> Envelope(ApprovalRequestedEventV1 payload) => new(
        Guid.CreateVersion7(), ApprovalRequestedEventV1.EventTypeName, DateTimeOffset.UtcNow,
        Tenant, null, Requester, Guid.CreateVersion7(), null, payload);

    private static EventEnvelope<ApprovalOutcomeEvent> DecisionEnvelope(string status) => new(
        Guid.CreateVersion7(), ApprovalOutcomeEvent.ApprovedEventType, DateTimeOffset.UtcNow,
        Tenant, null, null, Guid.CreateVersion7(), null,
        new ApprovalOutcomeEvent(
            Instance, "PO", Guid.CreateVersion7(), status, 1000m, "EGP",
            RecordNumber: "PO-2026-0007", RequesterId: Requester));

    private static ApprovalRequestedEventV1 ApprovalRequested(params Guid[] approvers) => new(
        Instance, "PO", Guid.CreateVersion7(), "PO-2026-0007", "pending",
        1000m, "EGP", approvers, Requester);

    private static EventEnvelope<ApprovalOverdueEventV1> OverdueEnvelope(string kind) => new(
        Guid.CreateVersion7(), ApprovalOverdueEventV1.EventTypeName, DateTimeOffset.UtcNow,
        Tenant, null, null, Guid.CreateVersion7(), null,
        new ApprovalOverdueEventV1(
            Instance, kind, Guid.CreateVersion7(), 1, "PO", Guid.CreateVersion7(), "PO-2026-0007",
            1000m, "EGP", 48,
            [kind == "reminder" ? ApproverA : ApproverB]));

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
