using System.Security.Cryptography;
using System.Text;
using Construction.Core.Contracts;
using Construction.Kernel.Tenancy;
using Construction.Platform.Core.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Core.Infrastructure.Jobs;

internal static class CoreJobSupport
{
    public static DateOnly TenantToday(DateTimeOffset utcNow, string? timeZoneId)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
                return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, tz).DateTime);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return DateOnly.FromDateTime(utcNow.UtcDateTime);
    }

    public static Guid DeterministicIntentId(string templateCode, TenantId tenantId, string discriminator)
    {
        var input = $"core:{templateCode}:{tenantId.Value:N}:{discriminator}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return new Guid(hash.AsSpan(0, 16));
    }

    public static async Task NotifyPermissionHoldersAsync(
        IServiceScopeFactory scopeFactory,
        IServiceProvider scopedServices,
        TenantId tenantId,
        string permissionCode,
        string templateCode,
        string discriminator,
        string link,
        string entityType,
        Guid? entityId,
        IReadOnlyDictionary<string, object?> parameters,
        ILogger logger,
        CancellationToken cancellationToken,
        Guid? projectId = null)
    {
        var audience = scopedServices.GetService<INotificationAudienceResolver>();
        var tenantSetter = scopedServices.GetService<ITenantSetter>();
        if (audience is null || tenantSetter is null)
        {
            return;
        }

        var users = await audience
            .ResolveUsersWithPermissionAsync(tenantId.Value, permissionCode, cancellationToken)
            .ConfigureAwait(false);
        if (users.Count == 0)
        {
            return;
        }

        var intent = new NotificationIntent(
            IntentId: DeterministicIntentId(templateCode, tenantId, discriminator),
            TemplateCode: templateCode,
            Recipients: users.Select(id => new NotificationRecipient(id)).ToArray(),
            Parameters: parameters,
            Link: link,
            EntityType: entityType,
            EntityId: entityId,
            ProjectId: projectId,
            Priority: "normal",
            ModuleCode: ModuleInfo.Code);

        await NotificationEnqueueSupport.SendAsync(
            scopeFactory,
            tenantSetter,
            logger,
            tenantId.Value,
            intent,
            cancellationToken).ConfigureAwait(false);
    }
}
