using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Infrastructure.Notifications;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform.Infrastructure.Jobs.Runner;

/// <summary>
/// PLT-209 Phase 6 (decision D4): the daily digest runs at 07:00 in the tenant's own time zone.
/// The runner already evaluates the cron per tenant and runs one window at most once, so the job
/// only has to turn the local date into one digest per user (BR-PLT-140).
/// </summary>
public sealed class NotificationDigestJob(IServiceScopeFactory scopeFactory) : IJob
{
    public string ModuleCode => "platform";

    public string JobName => "platform_notification_digest";

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(2);

    public string? Cron => "0 7 * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var localDate = LocalDate(context);
        await using var scope = scopeFactory.CreateAsyncScope();
        var digest = scope.ServiceProvider.GetRequiredService<NotificationDigestService>();
        await digest.RunAsync(context.TenantId.Value, localDate, cancellationToken).ConfigureAwait(false);
    }

    private static DateOnly LocalDate(JobContext context)
    {
        var zone = ResolveZone(context.TimeZoneId);
        var local = TimeZoneInfo.ConvertTime(context.Clock.UtcNow, zone);
        return DateOnly.FromDateTime(local.DateTime);
    }

    private static TimeZoneInfo ResolveZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return TimeZoneInfo.Utc;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }
}
