using Construction.Kernel.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Core.Application.Notifications;

/// <summary>
/// Shared plumbing for outbox notification handlers. A handler describes the intent; this helper
/// pins the tenant scope, resolves the scoped sender inside a fresh DI scope, and applies the same
/// retry rule everywhere: a transient failure is thrown back to the outbox, a permanent failure is
/// logged once and not retried (PLT-209 §5.2 and §13).
/// </summary>
public static class NotificationEnqueueSupport
{
    public static async Task SendAsync(
        IServiceScopeFactory scopeFactory,
        ITenantSetter tenantSetter,
        ILogger logger,
        Guid tenantId,
        NotificationIntent intent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(tenantSetter);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(intent);

        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException(
                $"Cannot enqueue template '{intent.TemplateCode}' without a valid tenant.");
        }

        using var tenantScope = tenantSetter.BeginScope(TenantId.From(tenantId));
        await using var scope = scopeFactory.CreateAsyncScope();

        var sender = scope.ServiceProvider.GetRequiredService<INotificationSender>();
        var result = await sender.EnqueueAsync(intent, cancellationToken).ConfigureAwait(false);

        if (result.HasTransientFailure)
        {
            throw new InvalidOperationException(
                $"Notification enqueue failed for template '{intent.TemplateCode}': " +
                string.Join(", ", result.Failures.Select(failure => failure.ErrorClass)));
        }

        if (result.IsFailure)
        {
            logger.LogError(
                "Notification enqueue classified as {Outcome} for template {TemplateCode}: {Failures}",
                result.Outcome,
                intent.TemplateCode,
                string.Join(", ", result.Failures.Select(failure => failure.ErrorClass)));
        }
    }
}
