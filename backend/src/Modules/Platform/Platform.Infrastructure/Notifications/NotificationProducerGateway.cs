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
/// tenant RBAC (and project membership when <see cref="NotificationProducerRequest.ProjectId"/> is set)
/// through <see cref="INotificationAudienceResolver"/>; the intent id is deterministic per module,
/// template, tenant and discriminator so an outbox retry cannot duplicate it.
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

        if (request.TenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId is required.", nameof(request));
        }
        if (string.IsNullOrWhiteSpace(request.ModuleCode))
        {
            throw new ArgumentException("ModuleCode is required.", nameof(request));
        }
        if (string.IsNullOrWhiteSpace(request.TemplateCode))
        {
            throw new ArgumentException("TemplateCode is required.", nameof(request));
        }
        if (string.IsNullOrWhiteSpace(request.PermissionCode))
        {
            throw new ArgumentException("PermissionCode is required.", nameof(request));
        }
        if (string.IsNullOrWhiteSpace(request.Discriminator))
        {
            throw new ArgumentException("Discriminator is required.", nameof(request));
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var audience = scope.ServiceProvider.GetRequiredService<INotificationAudienceResolver>();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();

        var users = await audience
            .ResolveUsersWithPermissionAsync(
                request.TenantId,
                request.PermissionCode,
                request.ProjectId,
                cancellationToken)
            .ConfigureAwait(false);
        if (users.Count == 0)
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug(
                    "No authorized recipients found for {TemplateCode} ({PermissionCode}) in tenant {TenantId} project {ProjectId}.",
                    request.TemplateCode,
                    request.PermissionCode,
                    request.TenantId,
                    request.ProjectId);
            }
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
