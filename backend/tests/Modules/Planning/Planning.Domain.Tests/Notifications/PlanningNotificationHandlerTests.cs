using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Events;
using Construction.Planning.Infrastructure.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Construction.Planning.Domain.Tests.Notifications;

/// <summary>
/// Verifies that every Planning site-request notification producer supplies exact destination
/// metadata (entity, project, link, permission, priority, parameters) and skips invalid events.
/// </summary>
public sealed class PlanningNotificationHandlerTests
{
    private static readonly Guid Tenant = Guid.Parse("9a111111-1111-7111-8111-111111111111");
    private static readonly Guid Project = Guid.Parse("9a222222-2222-7222-8222-222222222222");
    private static readonly Guid OtherProject = Guid.Parse("9a333333-3333-7333-8333-333333333333");
    private static readonly Guid SiteRequestId = Guid.Parse("9a444444-4444-7444-8444-444444444444");

    [Fact]
    public async Task Site_request_confirmed_targets_the_exact_request_and_maps_priority()
    {
        var gateway = new RecordingGateway();
        var handler = new SiteRequestConfirmedNotificationHandler(
            gateway, NullLogger<SiteRequestConfirmedNotificationHandler>.Instance);

        await handler.HandleAsync(Envelope(
            new SiteRequestConfirmedV1(
                SiteRequestId, "SR-2026-0001", "material", Guid.NewGuid(), "EGP",
                null, null, new DateOnly(2026, 12, 5), "urgent",
                Guid.NewGuid(), Guid.NewGuid(), "within", false, null, []),
            projectId: Project));

        var request = Assert.Single(gateway.Requests);
        Assert.Equal("plan.site_request.confirmed", request.TemplateCode);
        Assert.Equal("planning", request.ModuleCode);
        Assert.Equal("site_request", request.EntityType);
        Assert.Equal(SiteRequestId, request.EntityId);
        Assert.Equal(Project, request.ProjectId);
        Assert.Equal($"/site/requests/{SiteRequestId}", request.Link);
        Assert.Equal(PlanningPermissions.SiteRequestView, request.PermissionCode);
        Assert.Equal("high", request.Priority);
        Assert.Equal("SR-2026-0001", request.Parameters["number"]);
        Assert.Equal("2026-12-05", request.Parameters["date"]);
        Assert.Equal(Tenant, request.TenantId);
        Assert.Contains(SiteRequestId.ToString("N"), request.DedupeKey, StringComparison.Ordinal);

        await handler.HandleAsync(Envelope(
            new SiteRequestConfirmedV1(
                SiteRequestId, "SR-2026-0002", "material", Guid.NewGuid(), "EGP",
                null, null, new DateOnly(2026, 12, 5), "normal",
                Guid.NewGuid(), Guid.NewGuid(), "within", false, null, []),
            projectId: Project));
        Assert.Equal("normal", gateway.Requests[1].Priority);
    }

    [Fact]
    public async Task Site_request_confirmed_is_skipped_without_a_project()
    {
        var gateway = new RecordingGateway();
        var handler = new SiteRequestConfirmedNotificationHandler(
            gateway, NullLogger<SiteRequestConfirmedNotificationHandler>.Instance);

        await handler.HandleAsync(Envelope(
            new SiteRequestConfirmedV1(
                SiteRequestId, "SR-2026-0003", "material", Guid.NewGuid(), "EGP",
                null, null, new DateOnly(2026, 12, 5), "normal",
                Guid.NewGuid(), Guid.NewGuid(), "within", false, null, []),
            projectId: null));

        Assert.Empty(gateway.Requests);
    }

    [Fact]
    public async Task Site_request_completed_uses_payload_project_and_falls_back_to_envelope()
    {
        var gateway = new RecordingGateway();
        var handler = new SiteRequestCompletedNotificationHandler(
            gateway, NullLogger<SiteRequestCompletedNotificationHandler>.Instance);

        await handler.HandleAsync(Envelope(
            new SiteRequestCompletedV1(SiteRequestId, "SR-2026-0004", Project, Guid.NewGuid()),
            projectId: OtherProject));
        await handler.HandleAsync(Envelope(
            new SiteRequestCompletedV1(SiteRequestId, "SR-2026-0005", Guid.Empty, null),
            projectId: Project));

        Assert.Equal(2, gateway.Requests.Count);
        var first = gateway.Requests[0];
        Assert.Equal("plan.site_request.completed", first.TemplateCode);
        Assert.Equal("site_request", first.EntityType);
        Assert.Equal(SiteRequestId, first.EntityId);
        Assert.Equal(Project, first.ProjectId);
        Assert.Equal($"/site/requests/{SiteRequestId}", first.Link);
        Assert.Equal(PlanningPermissions.SiteRequestView, first.PermissionCode);
        Assert.Equal("normal", first.Priority);
        Assert.Equal("SR-2026-0004", first.Parameters["number"]);

        Assert.Equal(Project, gateway.Requests[1].ProjectId);
        Assert.Equal("SR-2026-0005", gateway.Requests[1].Parameters["number"]);
    }

    [Fact]
    public async Task Site_request_cancelled_targets_the_exact_request()
    {
        var gateway = new RecordingGateway();
        var handler = new SiteRequestCancelledNotificationHandler(
            gateway, NullLogger<SiteRequestCancelledNotificationHandler>.Instance);

        await handler.HandleAsync(Envelope(
            new SiteRequestCancelledV1(SiteRequestId, "SR-2026-0006", Project),
            projectId: null));

        var request = Assert.Single(gateway.Requests);
        Assert.Equal("plan.site_request.cancelled", request.TemplateCode);
        Assert.Equal("site_request", request.EntityType);
        Assert.Equal(SiteRequestId, request.EntityId);
        Assert.Equal(Project, request.ProjectId);
        Assert.Equal($"/site/requests/{SiteRequestId}", request.Link);
        Assert.Equal("SR-2026-0006", request.Parameters["number"]);
    }

    [Fact]
    public async Task Handlers_skip_events_without_a_tenant_or_payload()
    {
        var gateway = new RecordingGateway();
        var cancelled = new SiteRequestCancelledNotificationHandler(
            gateway, NullLogger<SiteRequestCancelledNotificationHandler>.Instance);
        var completed = new SiteRequestCompletedNotificationHandler(
            gateway, NullLogger<SiteRequestCompletedNotificationHandler>.Instance);

        await cancelled.HandleAsync(new EventEnvelope<SiteRequestCancelledV1>(
            Guid.CreateVersion7(), SiteRequestCancelledV1.EventTypeName, FixedNow,
            Guid.Empty, Project, null, Guid.CreateVersion7(), null,
            new SiteRequestCancelledV1(SiteRequestId, "SR-1", Project)));
        await completed.HandleAsync(new EventEnvelope<SiteRequestCompletedV1>(
            Guid.CreateVersion7(), SiteRequestCompletedV1.EventTypeName, FixedNow,
            Tenant, Project, null, Guid.CreateVersion7(), null, null!));

        Assert.Empty(gateway.Requests);
    }

    private static readonly DateTimeOffset FixedNow = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    private static EventEnvelope<T> Envelope<T>(T payload, Guid? projectId) => new(
        Guid.CreateVersion7(), typeof(T).Name, FixedNow,
        Tenant, projectId, Guid.CreateVersion7(), Guid.CreateVersion7(), null, payload);

    private sealed class RecordingGateway : INotificationProducerGateway
    {
        public List<NotificationProducerRequest> Requests { get; } = [];

        public Task EnqueueByPermissionAsync(
            NotificationProducerRequest request,
            CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.CompletedTask;
        }
    }
}
