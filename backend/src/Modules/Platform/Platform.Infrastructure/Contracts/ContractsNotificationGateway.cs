using System.Security.Cryptography;
using System.Text;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Infrastructure.Contracts;

internal sealed class ContractsNotificationGateway(
    IServiceScopeFactory scopeFactory,
    ILogger<ContractsNotificationGateway> logger) : IContractsNotificationGateway
{
    public async Task EnqueueByPermissionAsync(
        ContractsNotificationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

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
            return;
        }

        var intentId = DeterministicIntentId(request.TemplateCode, request.TenantId, request.Discriminator);
        var intent = new NotificationIntent(
            IntentId: intentId,
            TemplateCode: request.TemplateCode,
            Recipients: users.Select(id => new NotificationRecipient(id)).ToArray(),
            Parameters: request.Parameters,
            Link: request.Link,
            EntityType: request.EntityType,
            EntityId: request.EntityId,
            ProjectId: request.ProjectId,
            Priority: request.Priority,
            DedupeKey: request.DedupeKey,
            ModuleCode: "contracts");

        await NotificationEnqueueSupport.SendAsync(
            scopeFactory,
            tenantSetter,
            logger,
            request.TenantId,
            intent,
            cancellationToken).ConfigureAwait(false);
    }

    internal static Guid DeterministicIntentId(string templateCode, Guid tenantId, string discriminator)
    {
        var input = $"contracts:{templateCode}:{tenantId:N}:{discriminator}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return new Guid(hash.AsSpan(0, 16));
    }
}

