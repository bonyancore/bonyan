using System.Security.Cryptography;
using System.Text;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Infrastructure.Notifications;

/// <summary>
/// Generic producer gateway used by module notification handlers. The audience is resolved from
/// tenant RBAC through <see cref="INotificationAudienceResolver"/>; the intent id is deterministic
/// per module, template, tenant and discriminator so an outbox retry cannot duplicate it.
/// </summary>
internal sealed class NotificationProducerGateway(
    IServiceScopeFactory scopeFactory,
    ILogger<NotificationProducerGateway> logger) : INotificationProducerGateway
{
    public async Task EnqueueByPermissionAsync(
        NotificationProducerRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.TenantId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.ModuleCode) ||
            string.IsNullOrWhiteSpace(request.TemplateCode) ||
            string.IsNullOrWhiteSpace(request.PermissionCode) ||
            string.IsNullOrWhiteSpace(request.Discriminator))
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var audience = scope.ServiceProvider.GetService<INotificationAudienceResolver>();
        var tenantSetter = scope.ServiceProvider.GetService<ITenantSetter>();
        if (audience is null || tenantSetter is null)
        {
            return;
        }

        var users = await audience
            .ResolveUsersWithPermissionAsync(request.TenantId, request.PermissionCode, cancellationToken)
            .ConfigureAwait(false);
        if (users.Count == 0)
        {
            return;
        }

        var intent = new NotificationIntent(
            IntentId: DeterministicIntentId(
                request.ModuleCode, request.TemplateCode, request.TenantId, request.Discriminator),
            TemplateCode: request.TemplateCode,
            Recipients: users.Select(id => new NotificationRecipient(id)).ToArray(),
            Parameters: request.Parameters,
            Link: request.Link,
            EntityType: request.EntityType,
            EntityId: request.EntityId,
            ProjectId: request.ProjectId,
            Priority: request.Priority,
            DedupeKey: request.DedupeKey,
            ModuleCode: request.ModuleCode);

        await NotificationEnqueueSupport.SendAsync(
            scopeFactory,
            tenantSetter,
            logger,
            request.TenantId,
            intent,
            cancellationToken).ConfigureAwait(false);
    }

    internal static Guid DeterministicIntentId(
        string moduleCode,
        string templateCode,
        Guid tenantId,
        string discriminator)
    {
        var input = $"{moduleCode}:{templateCode}:{tenantId:N}:{discriminator}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return new Guid(hash.AsSpan(0, 16));
    }
}
