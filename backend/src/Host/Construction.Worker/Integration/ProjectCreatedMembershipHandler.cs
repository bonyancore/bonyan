using Construction.Core.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Core.Application.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Worker.Integration;

/// <summary>
/// Host composition-root integration consumer for <c>core.project.created.v1</c> (Spec 01 §8.2, PLT-108).
/// Bridges Core's <see cref="ProjectCreatedV1"/> event to Platform's <see cref="IProjectMembershipService"/>
/// without introducing a Platform-to-Core project reference (Spec 00 §2.1).
/// Duplicate deliveries are suppressed both by <see cref="IdempotentConsumer{TEvent}"/> (<c>platform.processed_events</c>)
/// and by <see cref="IProjectMembershipService.SeedProjectCreatorAsync"/>'s unique upsert.
/// </summary>
public sealed class ProjectCreatedMembershipHandler(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : IdempotentConsumer<ProjectCreatedV1>(eventStore, tenantSetter)
{
    public const string HandlerConsumerName = "platform.project_created_membership_seeder";

    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    public override string ModuleCode => "platform";

    public override string ConsumerName => HandlerConsumerName;

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<ProjectCreatedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var projectId = envelope.Payload.ProjectId != Guid.Empty
            ? envelope.Payload.ProjectId
            : envelope.ProjectId ?? Guid.Empty;

        var creatorUserId = envelope.ActorId ?? Guid.Empty;
        if (projectId == Guid.Empty || creatorUserId == Guid.Empty)
        {
            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var membershipService = scope.ServiceProvider.GetRequiredService<IProjectMembershipService>();
        await membershipService
            .SeedProjectCreatorAsync(envelope.TenantId, projectId, creatorUserId, cancellationToken)
            .ConfigureAwait(false);
    }
}
