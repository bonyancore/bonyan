using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Application.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform.Infrastructure.Jobs.Runner;

/// <summary>
/// PLT-220 snooze release job: returns <c>snoozed</c> tasks to <c>open</c> once their
/// <c>snoozed_until</c> time arrives. Runs every minute per tenant.
/// </summary>
public sealed class TaskSnoozeReleaseJob(IServiceScopeFactory scopeFactory) : IJob
{
    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    public string ModuleCode => "platform";

    public string JobName => "platform_task_snooze_release";

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(2);

    public string? Cron => "* * * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITaskService>();
        await tasks.ReleaseSnoozedAsync(context.TenantId.Value, cancellationToken).ConfigureAwait(false);
    }
}
