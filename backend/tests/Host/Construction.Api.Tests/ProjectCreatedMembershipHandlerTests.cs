extern alias WorkerHost;

using Construction.Core.Contracts.Events;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Identity;
using Microsoft.Extensions.DependencyInjection;
using WorkerHost::Construction.Worker.Integration;
using Xunit;

namespace Construction.Api.Tests;

public sealed class ProjectCreatedMembershipHandlerTests
{
    private sealed class RecordingMembershipService : IProjectMembershipService
    {
        public List<(Guid TenantId, Guid ProjectId, Guid CreatorUserId)> SeedCalls { get; } = [];

        public Task<IReadOnlyList<ProjectMemberResponse>> ListMembersAsync(
            Guid tenantId, Guid projectId, bool includeEnded = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ProjectMemberResponse>>([]);

        public Task<Result<ProjectMemberResponse>> AddMemberAsync(
            Guid tenantId, Guid projectId, Guid actorId, AddProjectMemberRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<ProjectMemberResponse>> UpdateMemberAsync(
            Guid tenantId, Guid projectId, Guid targetUserId, Guid actorId, UpdateProjectMemberRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result> EndMemberAsync(
            Guid tenantId, Guid projectId, Guid targetUserId, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SeedProjectCreatorAsync(
            Guid tenantId, Guid projectId, Guid creatorUserId, CancellationToken cancellationToken = default)
        {
            SeedCalls.Add((tenantId, projectId, creatorUserId));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task HandleAsync_SeedsProjectCreatorOnce_AndSuppressesDuplicateEventDelivery()
    {
        var recordingService = new RecordingMembershipService();
        var services = new ServiceCollection();
        services.AddScoped<IProjectMembershipService>(_ => recordingService);
        await using var sp = services.BuildServiceProvider();

        var eventStore = new InMemoryProcessedEventStore();
        var tenantSetter = new AsyncLocalTenantContext();
        var handler = new ProjectCreatedMembershipHandler(
            eventStore,
            tenantSetter,
            sp.GetRequiredService<IServiceScopeFactory>());

        var tenantId = Ids.New();
        var projectId = Ids.New();
        var actorId = Ids.New();

        var payload = new ProjectCreatedV1(
            ProjectId: projectId,
            Code: "PRJ-0001",
            NameAr: "مشروع اختبار",
            ProjectType: "commercial",
            ContractCurrency: "EGP",
            ClientPartyId: null,
            Status: "draft",
            Origin: "manual");

        var envelope = EventEnvelope<ProjectCreatedV1>.Create(
            payload: payload,
            tenantId: tenantId,
            projectId: projectId,
            actorId: actorId);

        // First delivery seeds creator
        await handler.HandleAsync(envelope);
        // Duplicate delivery with same EventId is suppressed by IdempotentConsumer
        await handler.HandleAsync(envelope);

        var call = Assert.Single(recordingService.SeedCalls);
        Assert.Equal(tenantId, call.TenantId);
        Assert.Equal(projectId, call.ProjectId);
        Assert.Equal(actorId, call.CreatorUserId);
    }
}
